using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;

namespace TightLines.Web.Endpoints;

public static class InteractionEndpoints
{
    private const int PageSize = 20;

    public static RouteGroupBuilder MapInteractionEndpoints(this IEndpointRouteBuilder app)
    {
        var post = app.MapGroup("/api/posts/{id:int}").WithTags("Interactions").WithNoStore();
        post.MapPost("/like", (int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            SetLiked(id, user, db, ct, liked: true)).RequireAuthorization();
        post.MapDelete("/like", (int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            SetLiked(id, user, db, ct, liked: false)).RequireAuthorization();
        post.MapGet("/likes", GetLikes);
        post.MapGet("/comments", GetComments);
        post.MapPost("/comments", AddComment).RequireAuthorization();
        post.MapDelete("/comments/{commentId:int}", DeleteComment).RequireAuthorization();
        return post;
    }

    // Writes use Read Committed. The final count query checks access again on a fresh snapshot.
    // If access was lost, leaving the transaction uncommitted rolls back the change.
    private static async Task<IResult> SetLiked(int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct,
        bool liked)
    {
        if (user.ViewerId() is not int viewerId)
        {
            return Results.Unauthorized();
        }
        if (!await db.VisiblePosts(viewerId).AnyAsync(p => p.Id == id, ct))
        {
            return PostEndpoints.Missing();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (liked)
        {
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
        }
        else
        {
            await db.Likes.Where(l => l.PostId == id && l.UserId == viewerId).ExecuteDeleteAsync(ct);
        }

        var likes = db.ActiveLikes();
        var state = await db.VisiblePosts(viewerId)
            .Where(p => p.Id == id)
            .Select(p => new LikeState(
                likes.Count(l => l.PostId == p.Id),
                likes.Any(l => l.PostId == p.Id && l.UserId == viewerId)))
            .SingleOrDefaultAsync(ct);
        if (state is null)
        {
            return PostEndpoints.Missing();
        }

        await transaction.CommitAsync(ct);
        return Results.Ok(state);
    }

    private static async Task<IResult> GetLikes(int id, string? cursor, ClaimsPrincipal user, AppDbContext db,
        CancellationToken ct)
    {
        var viewerId = user.ViewerId();
        var likes = db.ActiveLikes();
        var identifiable = db.IdentifiableLikes(viewerId).Where(l => l.PostId == id);

        // Each page reads access, counts and identities from the same PostgreSQL snapshot.
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var counts = await db.VisiblePosts(viewerId)
            .Where(p => p.Id == id)
            .Select(p => new { All = likes.Count(l => l.PostId == p.Id), Identifiable = identifiable.Count() })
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

        await snapshot.CommitAsync(ct);
        var items = rows.Take(PageSize).Select(r => r.Liker).ToArray();
        var nextCursor = rows.Count > PageSize ? PageCursor.After(rows[PageSize - 1].CreatedAt, items[^1].Id) : null;
        return Results.Ok(new LikerPage(items, nextCursor, counts.All, counts.All - counts.Identifiable));
    }

    private static async Task<IResult> GetComments(int id, string? cursor, ClaimsPrincipal user, AppDbContext db,
        CancellationToken ct)
    {
        var viewerId = user.ViewerId();
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await db.VisiblePosts(viewerId).AnyAsync(p => p.Id == id, ct))
        {
            return PostEndpoints.Missing();
        }

        var comments = db.VisibleComments(viewerId).Where(c => c.PostId == id);
        var page = comments;
        if (cursor is not null)
        {
            if (!PageCursor.TryParse(cursor, out var last))
            {
                return PageCursor.Invalid();
            }

            var (at, commentId) = last;
            page = page.Where(c => EF.Functions.LessThan(
                ValueTuple.Create(c.CreatedAt, c.Id), ValueTuple.Create(at, commentId)));
        }

        // One extra row shows whether there is another page.
        var rows = await ToPostComments(page
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .Take(PageSize + 1), viewerId).ToListAsync(ct);

        var count = await comments.CountAsync(ct);
        await snapshot.CommitAsync(ct);

        var items = rows.Take(PageSize).ToArray();
        var nextCursor = rows.Count > PageSize ? PageCursor.After(items[^1].CreatedAt, items[^1].Id) : null;
        return Results.Ok(new CommentPage(items, nextCursor, count));
    }

    private static async Task<IResult> AddComment(int id, AddCommentRequest request, ClaimsPrincipal user,
        AppDbContext db, CancellationToken ct)
    {
        if (user.ViewerId() is not int viewerId)
        {
            return Results.Unauthorized();
        }
        if (!await db.VisiblePosts(viewerId).AnyAsync(p => p.Id == id, ct))
        {
            return PostEndpoints.Missing();
        }

        var body = request.Body?.Trim() ?? string.Empty;
        if (body.Length is 0 or > Comment.MaxBodyLength)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["body"] = [$"Write a comment of 1 to {Comment.MaxBodyLength} characters."],
            });
        }

        var comment = new Comment { PostId = id, AuthorId = viewerId, Body = body };
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        db.Comments.Add(comment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // The post was deleted after the access check.
            return PostEndpoints.Missing();
        }

        var saved = await ToPostComments(db.VisibleComments(viewerId).Where(c => c.Id == comment.Id), viewerId)
            .SingleOrDefaultAsync(ct);
        var count = await GetVisiblePostCommentCount(id, viewerId, db, ct);
        if (saved is null || count is null)
        {
            return PostEndpoints.Missing();
        }

        await transaction.CommitAsync(ct);
        return Results.Json(new AddCommentResponse(saved, count.Value), statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> DeleteComment(int id, int commentId, ClaimsPrincipal user, AppDbContext db,
        CancellationToken ct)
    {
        if (user.ViewerId() is not int viewerId)
        {
            return Results.Unauthorized();
        }
        if (!await db.VisiblePosts(viewerId).AnyAsync(p => p.Id == id, ct))
        {
            return PostEndpoints.Missing();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        // Same permission as CanDelete in ToPostComments.
        var deleted = await db.VisibleComments(viewerId)
            .Where(c => c.Id == commentId && c.PostId == id &&
                        (c.AuthorId == viewerId || c.Post.AuthorId == viewerId))
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
        {
            return Results.Problem(statusCode: 404, title: "Comment not found.");
        }

        var count = await GetVisiblePostCommentCount(id, viewerId, db, ct);
        if (count is null)
        {
            return PostEndpoints.Missing();
        }

        await transaction.CommitAsync(ct);
        return Results.Ok(new DeleteCommentResponse(count.Value));
    }

    // Zero means an empty discussion. Null means the post is no longer available.
    private static Task<int?> GetVisiblePostCommentCount(int postId, int viewerId, AppDbContext db, CancellationToken ct)
    {
        var comments = db.VisibleComments(viewerId);
        return db.VisiblePosts(viewerId)
            .Where(p => p.Id == postId)
            .Select(p => (int?)comments.Count(c => c.PostId == p.Id))
            .SingleOrDefaultAsync(ct);
    }

    private static IQueryable<PostComment> ToPostComments(IQueryable<Comment> comments, int? viewerId) =>
        comments.Select(c => new PostComment(
            c.Id,
            new PostAuthor(c.AuthorId, c.Author.UserName!, c.Author.DisplayName,
                AvatarEndpoints.Url(c.Author.UserName!, c.Author.AvatarKey)),
            c.Body,
            c.CreatedAt,
            c.AuthorId == viewerId || c.Post.AuthorId == viewerId));
}
