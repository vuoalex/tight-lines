namespace TightLines.Core.Enums;

public enum ModerationActionKind
{
    ApprovePhoto,
    RejectPhoto,
    Remove,
    Dismiss,
    Ban,
    ReturnToReview,
    Restore,
    Reopen, // Read-only compatibility with earlier history rows.
    Unban
}
