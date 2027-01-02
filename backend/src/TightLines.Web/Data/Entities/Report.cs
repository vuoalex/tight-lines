using TightLines.Core.Enums;

namespace TightLines.Web.Data.Entities;

public class Report
{
    public int Id { get; set; }
    public int ReporterId { get; set; }
    public int? PostId { get; set; }
    public int? CommentId { get; set; }
    public ModerationReason Reason { get; set; }
    public string? Note { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Open;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    // The closing action records who reviewed these reports and when.
    public int? ClosingActionId { get; set; }
}
