using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TightLines.Core.Enums;
using TightLines.Core.Moderation;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Endpoints;

public static class ReportEndpoints
{
    private sealed record ReportRequest(string? Reason, string? Note);

    public static RouteGroupBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var posts = app.MapGroup("/api/posts/{postId:int}").WithTags("Reports").RequireAuthorization().WithNoStore();
        posts.MapPost("/reports", (int postId, ReportRequest body, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            Submit(postId, null, body, user, db, ct));
        posts.MapPost("/comments/{commentId:int}/reports", (int postId, int commentId, ReportRequest body,
            ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            Submit(postId, commentId, body, user, db, ct));
        return posts;
    }

    private static async Task<IResult> Submit(int postId, int? commentId, ReportRequest body,
        ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (user.ViewerId() is not int reporterId) return Results.Unauthorized();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Lock just the target before checking visibility and counting. Two simultaneous reports
        // must see each other's changes when crossing the auto-hide threshold.
        var posts = db.VisiblePosts(reporterId).Where(p => p.Id == postId);
        Post? post = null;
        Comment? comment = null;
        IQueryable<Report> reports;
        if (commentId is int id)
        {
            await db.Database.ExecuteSqlAsync($"SELECT id FROM comments WHERE id = {id} AND post_id = {postId} FOR UPDATE", ct);
            comment = await db.VisibleComments(reporterId)
                .SingleOrDefaultAsync(c => c.Id == id && c.PostId == postId && posts.Any(), ct);
            if (comment is null) return Results.Problem(statusCode: 404, title: "Comment not found.");
            reports = db.Reports.Where(r => r.CommentId == id);
        }
        else
        {
            await db.Database.ExecuteSqlAsync($"SELECT id FROM posts WHERE id = {postId} FOR UPDATE", ct);
            post = await posts.SingleOrDefaultAsync(ct);
            if (post is null) return PostEndpoints.Missing();
            reports = db.Reports.Where(r => r.PostId == postId);
        }

        if (post?.AuthorId == reporterId || comment?.AuthorId == reporterId)
        {
            return Results.Problem(statusCode: 400, title: "You cannot report your own content.");
        }
        if (!Enum.TryParse<ModerationReason>(body.Reason, out var reason) ||
            Enum.GetName(reason) != body.Reason || !ModerationRules.IsValidReason(reason))
        {
            return Invalid("reason", "Choose a reason for reporting this content.");
        }
        if (!ModerationRules.TryNormalizeNote(reason, body.Note, out var note))
        {
            return Invalid("note", string.IsNullOrWhiteSpace(note)
                ? "Please explain why you chose Other."
                : $"Use at most {ModerationRules.MaxNoteLength} characters.");
        }

        // Even a dismissed report keeps the member's original reason and timestamp.
        if (await reports.AnyAsync(r => r.ReporterId == reporterId, ct)) return Results.NoContent();

        db.Reports.Add(new Report
        {
            ReporterId = reporterId,
            PostId = post?.Id,
            CommentId = comment?.Id,
            Reason = reason,
            Note = note,
        });

        // The new report is still in memory. Include it in the count before saving both changes.
        var openCount = await reports.CountAsync(r => r.Status == ReportStatus.Open, ct) + 1;
        if (comment is not null)
        {
            comment.ModerationStatus = ModerationRules.ForOpenReports(comment.ModerationStatus, openCount);
        }
        else if (post is not null)
        {
            var status = ModerationRules.ForOpenReports(post.ModerationStatus, openCount);
            if (post.ModerationStatus != status)
            {
                post.ModerationStatus = status;
                post.Version++;
            }
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
