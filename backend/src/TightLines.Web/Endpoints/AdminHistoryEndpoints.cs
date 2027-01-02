using Microsoft.EntityFrameworkCore;
using TightLines.Core.Enums;
using TightLines.Core.Moderation;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;
using static TightLines.Web.Endpoints.AdminEndpoints;

namespace TightLines.Web.Endpoints;

internal static class AdminHistoryEndpoints
{
    public static void MapAdminHistoryEndpoints(this RouteGroupBuilder admin)
    {
        admin.MapGet("/history", History);
        admin.MapPost("/history/{actionId:int}/return-to-review", (int actionId, DecisionRequest body,
            [AsParameters] AdminRequest request) => Reverse(actionId, ModerationActionKind.ReturnToReview, body, request));
        admin.MapPost("/history/{actionId:int}/restore", (int actionId, [AsParameters] AdminRequest request) =>
            Reverse(actionId, ModerationActionKind.Restore, null, request));
        admin.MapPost("/history/{actionId:int}/unban", (int actionId, [AsParameters] AdminRequest request) =>
            Reverse(actionId, ModerationActionKind.Unban, null, request));
    }

    private static async Task<IResult> History(string? cursor, AppDbContext db, CancellationToken ct)
    {
        var actions = db.ModerationActions.AsNoTracking();
        if (cursor is not null)
        {
            if (!PageCursor.TryParse(cursor, out var last)) return PageCursor.Invalid();
            actions = actions.Where(a => a.CreatedAt < last.CreatedAt || (a.CreatedAt == last.CreatedAt && a.Id < last.Id));
        }

        // History suggests a reversal. Check the target's current state only when the admin requests it.
        var rows = await (
            from a in actions
            join admin in db.Users on a.AdminId equals admin.Id
            orderby a.CreatedAt descending, a.Id descending
            select new
            {
                a.Id, a.CreatedAt, a.Kind, a.TargetType, a.TargetId, a.Reason, a.Note, a.ReversesActionId,
                Admin = new SocialUser(admin.Id, admin.UserName!, admin.DisplayName),
                Reversed = db.ModerationActions.Any(other => other.ReversesActionId == a.Id),
                Version = db.Posts.Where(p => a.TargetType == ModerationTarget.Post && p.Id == a.TargetId)
                    .Select(p => (int?)p.Version).SingleOrDefault(),
            }).Take(PageSize + 1).ToListAsync(ct);

        var items = rows.Take(PageSize).Select(a => new
        {
            a.Id, a.CreatedAt, a.Admin, a.Kind, a.TargetType, a.TargetId, a.Reason, a.Note, a.ReversesActionId, a.Version,
            Reversal = a.Reversed ? null : ModerationRules.ReversalFor(a.Kind),
        }).ToArray();
        var nextCursor = rows.Count > PageSize ? PageCursor.After(items[^1].CreatedAt, items[^1].Id) : null;
        return Results.Ok(new { items, nextCursor });
    }

    private static async Task<IResult> Reverse(int actionId, ModerationActionKind requested, DecisionRequest? body,
        AdminRequest request)
    {
        var (user, db, users, ct) = request;
        if (user.ViewerId() is not int adminId) return Results.Unauthorized();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var action = await db.ModerationActions.SingleOrDefaultAsync(a => a.Id == actionId, ct);
        if (action is null) return Results.NotFound();
        if (ModerationRules.ReversalFor(action.Kind) != requested) return Stale();

        var id = action.TargetId;
        var post = action.TargetType == ModerationTarget.Post ? await db.LockPost(id, ct) : null;
        var comment = action.TargetType == ModerationTarget.Comment ? await db.LockComment(id, ct) : null;
        var account = action.TargetType == ModerationTarget.User
            ? await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct)
            : null;
        if (post is null && comment is null && account is null) return Results.NotFound();
        if (await db.ModerationActions.AnyAsync(a => a.ReversesActionId == actionId, ct)) return Stale();

        switch (requested)
        {
            case ModerationActionKind.ReturnToReview when post is not null:
                if (CheckVersion(post, body) is { } error) return error;
                if (!ModerationRules.CanReturnToReview(post.State, action.Kind, post.ImageKey == action.ReviewedImageKey))
                    return Stale();

                // The same photo can go through a fresh review after leaving Public and coming back.
                var reviewedAgain = await db.ModerationActions.AnyAsync(a =>
                    a.TargetType == ModerationTarget.Post && a.TargetId == id && a.Id > action.Id &&
                    (a.Kind == ModerationActionKind.ApprovePhoto || a.Kind == ModerationActionKind.RejectPhoto), ct);
                if (reviewedAgain) return Stale();

                post.ImageReviewStatus = ImageReviewStatus.Pending;
                post.ImageRejectionId = null;
                post.Version++;
                break;
            case ModerationActionKind.Restore when post?.ModerationStatus == ModerationStatus.Removed:
                post.ModerationStatus = ModerationStatus.Active;
                post.Version++;
                break;
            case ModerationActionKind.Restore when comment?.ModerationStatus == ModerationStatus.Removed:
                comment.ModerationStatus = ModerationStatus.Active;
                break;
            case ModerationActionKind.Unban when account?.IsBanned == true:
                account.IsBanned = false;
                if (!(await users.UpdateSecurityStampAsync(account)).Succeeded) return Stale();
                break;
            default:
                return Stale();
        }

        db.ModerationActions.Add(new ModerationAction
        {
            AdminId = adminId, TargetType = action.TargetType, TargetId = id,
            Kind = requested, ReversesActionId = actionId,
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }
}
