using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TightLines.Web.Data;
using TightLines.Web.Dtos;

namespace TightLines.Web.Endpoints;

public static class InteractionEndpoints
{
    private const int PageSize = 20;

    public static RouteGroupBuilder MapInteractionEndpoints(this IEndpointRouteBuilder app)
    {
        var post = app.MapGroup("/api/posts/{id:int}").WithTags("Interactions").WithNoStore();
        post.MapPost("/like", Like).RequireAuthorization();
        post.MapDelete("/like", Unlike).RequireAuthorization();
        post.MapGet("/likes", GetLikes);
        return post;
    }

    private static async Task<IResult> Like(int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (user.ViewerId() is not int viewerId)
        {
            return Results.Unauthorized();
        }
        if (!await db.VisiblePosts(viewerId).AnyAsync(p => p.Id == id, ct))
        {
            return PostEndpoints.Missing();
        }

        try
        {
            // A repeated or simultaneous like keeps the first row and its time.
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO likes (post_id, user_id, created_at)
                VALUES ({id}, {viewerId}, {DateTimeOffset.UtcNow})
                ON CONFLICT (post_id, user_id) DO NOTHING
                """, ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            // The post was deleted after the access check.
            return PostEndpoints.Missing();
        }

        return await GetLikeState(id, viewerId, db, ct);
    }

    private static async Task<IResult> Unlike(int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (user.ViewerId() is not int viewerId)
        {
            return Results.Unauthorized();
        }
        if (!await db.VisiblePosts(viewerId).AnyAsync(p => p.Id == id, ct))
        {
            return PostEndpoints.Missing();
        }

        await db.Likes.Where(l => l.PostId == id && l.UserId == viewerId).ExecuteDeleteAsync(ct);
        return await GetLikeState(id, viewerId, db, ct);
    }

    private static async Task<IResult> GetLikeState(int postId, int viewerId, AppDbContext db, CancellationToken ct)
    {
        var state = await db.VisiblePosts(viewerId)
            .Where(p => p.Id == postId)
            .Select(p => new LikeState(
                db.Likes.Count(l => l.PostId == p.Id),
                db.Likes.Any(l => l.PostId == p.Id && l.UserId == viewerId)))
            .SingleOrDefaultAsync(ct);
        return state is null ? PostEndpoints.Missing() : Results.Ok(state);
    }

    private static async Task<IResult> GetLikes(int id, string? cursor, ClaimsPrincipal user, AppDbContext db,
        CancellationToken ct)
    {
        var viewerId = user.ViewerId();
        var identifiable = db.IdentifiableLikes(viewerId).Where(l => l.PostId == id);

        // Read both counts in one statement, so that a new like in between cannot distort the difference.
        var counts = await db.VisiblePosts(viewerId)
            .Where(p => p.Id == id)
            .Select(p => new { All = db.Likes.Count(l => l.PostId == p.Id), Identifiable = identifiable.Count() })
            .SingleOrDefaultAsync(ct);
        if (counts is null)
        {
            return PostEndpoints.Missing();
        }

        var page = identifiable;
        if (cursor is not null)
        {
            if (!PageCursor.TryParse(cursor, out var last))
            {
                return PageCursor.Invalid();
            }

            var (at, userId) = last;
            page = page.Where(l => EF.Functions.LessThan(
                ValueTuple.Create(l.CreatedAt, l.UserId), ValueTuple.Create(at, userId)));
        }

        // One extra row shows whether there is another page.
        var rows = await page
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.UserId)
            .Take(PageSize + 1)
            .Select(l => new
            {
                l.CreatedAt,
                Liker = new PostAuthor(l.UserId, l.User.UserName!, l.User.DisplayName,
                    AvatarEndpoints.Url(l.User.UserName!, l.User.AvatarKey)),
            })
            .ToListAsync(ct);

        var items = rows.Take(PageSize).Select(r => r.Liker).ToArray();
        var nextCursor = rows.Count > PageSize ? PageCursor.After(rows[PageSize - 1].CreatedAt, items[^1].Id) : null;
        return Results.Ok(new LikerPage(items, nextCursor, counts.All, counts.All - counts.Identifiable));
    }
}
