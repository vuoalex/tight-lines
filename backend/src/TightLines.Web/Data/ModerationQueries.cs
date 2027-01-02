using Microsoft.EntityFrameworkCore;
using TightLines.Core.Enums;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

internal static class ModerationQueries
{
    public static IQueryable<Post> PendingPhotos(this AppDbContext db) =>
        db.Posts.Where(p => p.ModerationStatus == ModerationStatus.Active && !p.Author.IsBanned &&
            p.ImageReviewStatus == ImageReviewStatus.Pending);

    public static IQueryable<Report> OpenReports(this AppDbContext db) =>
        db.Reports.Where(r => r.Status == ReportStatus.Open);

    // Serialize a decision with reports arriving on the same post or comment.
    public static Task<Post?> LockPost(this AppDbContext db, int id, CancellationToken ct) =>
        db.Posts.FromSql($"SELECT * FROM posts WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(ct);

    public static Task<Comment?> LockComment(this AppDbContext db, int id, CancellationToken ct) =>
        db.Comments.FromSql($"SELECT * FROM comments WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(ct);

    public static Task<int> CloseReports(this IQueryable<Report> reports, ModerationAction action, CancellationToken ct)
    {
        var status = action.Kind == ModerationActionKind.Dismiss ? ReportStatus.Dismissed : ReportStatus.Resolved;
        return reports.ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Status, status)
            .SetProperty(r => r.ClosingActionId, action.Id), ct);
    }
}
