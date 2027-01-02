using System.Data;
using Microsoft.EntityFrameworkCore;
using TightLines.Core.Enums;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Dtos;
using static TightLines.Web.Endpoints.AdminEndpoints;

namespace TightLines.Web.Endpoints;

internal static class AdminReportEndpoints
{
    public static void MapAdminReportEndpoints(this RouteGroupBuilder admin)
    {
        admin.MapGet("/reports", ReportGroups);
        admin.MapGet("/reports/{kind}/{id:int}", ReportDetails);
        admin.MapPost("/reports/{kind}/{id:int}/{decision}", (string kind, int id, string decision,
            DecisionRequest body, [AsParameters] AdminRequest request) => DecideReports(kind, id, decision, body, request));
        // Dismissing a comment needs neither a post version nor a reason.
        admin.MapPost("/reports/comments/{id:int}/dismiss", (int id, [AsParameters] AdminRequest request) =>
            DecideReports("comments", id, "dismiss", null, request));
    }

    private static async Task<IResult> ReportGroups(string? cursor, AppDbContext db, CancellationToken ct)
    {
        // Both types of report have the same compact row. Load content and notes only on the details page.
        var posts = from r in db.OpenReports()
                    join p in db.Posts on r.PostId equals p.Id
                    select new { r.Id, r.CreatedAt, Kind = "posts", TargetId = p.Id,
                        Handle = p.Author.UserName, p.Author.IsBanned, p.ModerationStatus };
        var comments = from r in db.OpenReports()
                       join c in db.Comments on r.CommentId equals c.Id
                       select new { r.Id, r.CreatedAt, Kind = "comments", TargetId = c.Id,
                           Handle = c.Author.UserName, c.Author.IsBanned, c.ModerationStatus };

        // Group before paging so every target appears once. The lowest report ID breaks time ties.
        var groups = posts.Concat(comments)
            .GroupBy(r => new { r.Kind, r.TargetId, r.Handle, r.IsBanned, r.ModerationStatus })
            .Select(g => new
            {
                g.Key.Kind, Id = g.Key.TargetId, g.Key.Handle, g.Key.IsBanned, g.Key.ModerationStatus,
                OpenCount = g.Count(), Oldest = g.Min(r => r.CreatedAt), FirstId = g.Min(r => r.Id),
            });
        if (cursor is not null)
        {
            if (!PageCursor.TryParse(cursor, out var last)) return PageCursor.Invalid();
            groups = groups.Where(g => g.Oldest > last.CreatedAt || (g.Oldest == last.CreatedAt && g.FirstId > last.Id));
        }

        var rows = await groups.OrderBy(g => g.Oldest).ThenBy(g => g.FirstId).Take(PageSize + 1).ToListAsync(ct);
        var page = rows.Take(PageSize).ToArray();
        var items = page.Select(g => new { g.Kind, g.Id, g.Handle, g.IsBanned, g.ModerationStatus, g.OpenCount, g.Oldest });
        var nextCursor = rows.Count > PageSize ? PageCursor.After(page[^1].Oldest, page[^1].FirstId) : null;
        return Results.Ok(new { items, nextCursor });
    }

    private static async Task<IResult> ReportDetails(string kind, int id, AppDbContext db, CancellationToken ct)
    {
        if (kind is not ("posts" or "comments")) return Results.NotFound();

        // Read the reports and the content they authorize from the same snapshot.
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var reports = kind == "posts"
            ? db.OpenReports().Where(r => r.PostId == id)
            : db.OpenReports().Where(r => r.CommentId == id);
        var items = await reports.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Select(r => new { r.CreatedAt, r.Reason, r.Note }).ToListAsync(ct);
        if (items.Count == 0) return Results.NotFound();

        if (kind == "posts")
        {
            var post = await db.Posts.AsNoTracking().Include(p => p.Author).SingleAsync(p => p.Id == id, ct);
            return Results.Ok(new { target = AdminPost.From(post), items });
        }

        var comment = await db.Comments.Where(c => c.Id == id).Select(c => new
        {
            c.Id, c.PostId, Text = c.Body, c.CreatedAt, c.ModerationStatus, c.Author.IsBanned,
            Author = new SocialUser(c.AuthorId, c.Author.UserName!, c.Author.DisplayName),
        }).SingleAsync(ct);
        return Results.Ok(new { target = comment, items });
    }

    private static async Task<IResult> DecideReports(string kind, int id, string decision, DecisionRequest? body,
        AdminRequest request)
    {
        var (user, db, users, ct) = request;
        if (user.ViewerId() is not int adminId) return Results.Unauthorized();
        if (kind is not ("posts" or "comments") || decision is not ("dismiss" or "remove" or "ban"))
            return Results.NotFound();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var post = kind == "posts" ? await db.LockPost(id, ct) : null;
        var comment = kind == "comments" ? await db.LockComment(id, ct) : null;
        if (post is null && comment is null) return Results.NotFound();
        if (post is not null && CheckVersion(post, body) is { } error) return error;

        var reports = post is not null
            ? db.OpenReports().Where(r => r.PostId == id)
            : db.OpenReports().Where(r => r.CommentId == id);
        if (!await reports.AnyAsync(ct)) return Stale();

        var action = new ModerationAction
        {
            AdminId = adminId, TargetId = id,
            TargetType = post is not null ? ModerationTarget.Post : ModerationTarget.Comment,
            Kind = decision switch
            {
                "dismiss" => ModerationActionKind.Dismiss,
                "remove" => ModerationActionKind.Remove,
                _ => ModerationActionKind.Ban,
            },
        };
        if (decision != "dismiss" && SetReason(action, body) is { } invalid) return invalid;

        if (decision == "ban")
        {
            // Banning the author leaves the content and its reports for a separate decision.
            var authorId = post?.AuthorId ?? comment!.AuthorId;
            var author = await db.Users.SingleOrDefaultAsync(u => u.Id == authorId, ct);
            if (author is null) return Results.NotFound();
            if (authorId == adminId || await users.IsInRoleAsync(author, AppRoles.Admin)) return Results.Forbid();
            if (author.IsBanned) return Stale();
            author.IsBanned = true;
            if (!(await users.UpdateSecurityStampAsync(author)).Succeeded) return Stale();
            action.TargetType = ModerationTarget.User;
            action.TargetId = authorId;
            db.ModerationActions.Add(action);
        }
        else
        {
            db.ModerationActions.Add(action);
            await db.SaveChangesAsync(ct);
            await reports.CloseReports(action, ct);
            var status = decision == "remove" ? ModerationStatus.Removed : ModerationStatus.Active;
            if (post is not null && post.ModerationStatus != status)
            {
                post.ModerationStatus = status;
                post.Version++;
            }
            if (comment is not null) comment.ModerationStatus = status;
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }
}
