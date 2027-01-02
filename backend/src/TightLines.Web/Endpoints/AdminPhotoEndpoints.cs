using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TightLines.Core.Enums;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;
using TightLines.Web.Services;
using static TightLines.Web.Endpoints.AdminEndpoints;

namespace TightLines.Web.Endpoints;

internal static class AdminPhotoEndpoints
{
    public static void MapAdminPhotoEndpoints(this RouteGroupBuilder admin)
    {
        admin.MapGet("/images/pending", PendingImages);
        admin.MapGet("/images/{postId:int}", ReviewImage);
        admin.MapPost("/images/{postId:int}/{decision}", DecidePhoto);
    }

    private static async Task<IResult> PendingImages(string? cursor, AppDbContext db, CancellationToken ct)
    {
        var photos = db.PendingPhotos();
        if (cursor is not null)
        {
            if (!PageCursor.TryParse(cursor, out var last)) return PageCursor.Invalid();
            photos = photos.Where(p => p.CreatedAt > last.CreatedAt || (p.CreatedAt == last.CreatedAt && p.Id > last.Id));
        }

        var rows = await photos.AsNoTracking().Include(p => p.Author)
            .OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).Take(PageSize + 1).ToListAsync(ct);
        var items = rows.Take(PageSize).Select(AdminPost.From).ToArray();
        var nextCursor = rows.Count > PageSize ? PageCursor.After(items[^1].CreatedAt, items[^1].Id) : null;
        return Results.Ok(new { items, nextCursor });
    }

    private static async Task<IResult> ReviewImage(int postId, int version, AppDbContext db,
        IImageStorageService storage, CancellationToken ct)
    {
        // A report on a comment alone grants no access to the parent photo.
        var pending = db.PendingPhotos();
        var reports = db.OpenReports();
        var image = await db.Posts.Where(p => p.Id == postId && p.ImageKey != null &&
                (pending.Any(q => q.Id == p.Id) || reports.Any(r => r.PostId == p.Id)))
            .Select(p => new { p.ImageKey, p.Version }).SingleOrDefaultAsync(ct);
        if (image is null) return Results.NotFound();
        if (image.Version != version) return Stale();

        var stream = await storage.OpenReadAsync(image.ImageKey!);
        return stream is null ? Results.NotFound() : Results.Stream(stream, "image/webp");
    }

    private static async Task<IResult> DecidePhoto(int postId, string decision, DecisionRequest? body,
        ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (user.ViewerId() is not int adminId) return Results.Unauthorized();
        if (decision is not ("approve" or "reject" or "remove")) return Results.NotFound();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var post = await db.LockPost(postId, ct);
        if (post is null) return Results.NotFound();
        if (CheckVersion(post, body) is { } error) return error;
        if (!await db.PendingPhotos().AnyAsync(p => p.Id == postId, ct)) return Stale();

        var action = new ModerationAction
        {
            AdminId = adminId, TargetType = ModerationTarget.Post, TargetId = postId,
            ReviewedImageKey = post.ImageKey,
            Kind = decision switch
            {
                "approve" => ModerationActionKind.ApprovePhoto,
                "reject" => ModerationActionKind.RejectPhoto,
                _ => ModerationActionKind.Remove,
            },
        };
        if (decision != "approve" && SetReason(action, body) is { } invalid) return invalid;
        db.ModerationActions.Add(action);
        await db.SaveChangesAsync(ct);

        if (decision == "remove")
        {
            post.ModerationStatus = ModerationStatus.Removed;
            await db.OpenReports().Where(r => r.PostId == postId).CloseReports(action, ct);
        }
        else
        {
            post.ImageReviewStatus = decision == "approve" ? ImageReviewStatus.Approved : ImageReviewStatus.Rejected;
            post.ImageRejectionId = decision == "reject" ? action.Id : null;
        }
        post.Version++;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }
}
