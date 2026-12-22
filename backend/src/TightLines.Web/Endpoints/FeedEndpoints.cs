using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TightLines.Core.Visibility;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;

namespace TightLines.Web.Endpoints;

public static class FeedEndpoints
{
    private const int PageSize = 10;

    public static RouteGroupBuilder MapFeedEndpoints(this IEndpointRouteBuilder app)
    {
        var lists = app.MapGroup("/api").WithTags("Feeds").WithNoStore();
        lists.MapGet("/gallery", GetGallery);
        lists.MapGet("/feed", GetFeed).RequireAuthorization();
        lists.MapGet("/profiles/{handle}/posts", GetProfilePosts);
        return lists;
    }

    private static Task<IResult> GetGallery(string? cursor, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        // The guest view keeps unapproved photos out for everyone, including the author's friends.
        var posts = db.VisiblePosts(null).Where(p => p.ImageKey != null);
        var viewerId = user.ViewerId();
        if (viewerId is int id)
        {
            var blocked = db.BlockedInEitherDirection(id);
            posts = posts.Where(p => !blocked.Contains(p.AuthorId));
        }

        return GetPage(posts, cursor, viewerId, ct);
    }

    private static async Task<IResult> GetFeed(string? cursor, ClaimsPrincipal user, AppDbContext db,
        CancellationToken ct)
    {
        if (user.ViewerId() is not int id)
        {
            return Results.Unauthorized();
        }

        var followed = db.FollowedBy(id);
        var friends = db.FriendsOf(id);
        var posts = db.VisiblePosts(id)
            .Where(p => followed.Contains(p.AuthorId) || friends.Contains(p.AuthorId));
        return await GetPage(posts, cursor, id, ct);
    }

    private static async Task<IResult> GetProfilePosts(string handle, string? cursor, ClaimsPrincipal user,
        UserManager<AppUser> users, AppDbContext db, CancellationToken ct)
    {
        var viewerId = user.ViewerId();
        var profile = await ProfileEndpoints.FindProfile(users.NormalizeName(handle), viewerId, db, ct);
        if (profile is null || !VisibilityRules.CanView(profile.Owner.ProfileVisibility, profile.Viewer))
        {
            return ProfileEndpoints.ProfileNotFound();
        }

        var posts = db.VisiblePosts(viewerId).Where(p => p.AuthorId == profile.Owner.Id);
        return await GetPage(posts, cursor, viewerId, ct);
    }

    // `posts` must already contain every visibility and list filter, so that a page is never short.
    private static async Task<IResult> GetPage(IQueryable<Post> posts, string? cursor, int? viewerId,
        CancellationToken ct)
    {
        if (cursor is not null)
        {
            if (!PostCursor.TryParse(cursor, out var last))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["cursor"] = ["The cursor is invalid."],
                });
            }

            var (at, id) = last;
            posts = posts.Where(p => EF.Functions.LessThan(
                ValueTuple.Create(p.CreatedAt, p.Id), ValueTuple.Create(at, id)));
        }

        // One extra row shows whether there is another page.
        var rows = await posts.AsNoTracking()
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Take(PageSize + 1)
            .Select(p => new
            {
                Post = p,
                Author = new PostAuthor(p.AuthorId, p.Author.UserName!, p.Author.DisplayName,
                    AvatarEndpoints.Url(p.Author.UserName!, p.Author.AvatarKey)),
            })
            .ToListAsync(ct);

        var items = rows.Take(PageSize)
            .Select(r => PostEndpoints.ToResponse(r.Post, r.Author, r.Post.AuthorId == viewerId))
            .ToArray();
        return Results.Ok(new PostPage(items, rows.Count > PageSize ? PostCursor.After(rows[PageSize - 1].Post) : null));
    }
}
