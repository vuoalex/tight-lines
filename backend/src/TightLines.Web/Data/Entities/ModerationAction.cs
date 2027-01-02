using TightLines.Core.Enums;

namespace TightLines.Web.Data.Entities;

public class ModerationAction
{
    public int Id { get; set; }
    public int AdminId { get; set; }
    public ModerationActionKind Kind { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ModerationReason? Reason { get; set; }
    public string? Note { get; set; }
    public int? ReversesActionId { get; set; }

    // Keep history when a post or comment is deleted, without copying its contents.
    public ModerationTarget TargetType { get; set; }
    public int TargetId { get; set; }
    public string? ReviewedImageKey { get; set; }
}
