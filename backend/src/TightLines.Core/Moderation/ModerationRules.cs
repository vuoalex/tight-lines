using TightLines.Core.Enums;
using TightLines.Core.Posts;

namespace TightLines.Core.Moderation;

public static class ModerationRules
{
    public const int AutoHideThreshold = 10;
    public const int MaxNoteLength = 500;

    public static bool IsValidReason(ModerationReason? reason, bool photoRejection = false) => reason switch
    {
        ModerationReason.Spam or ModerationReason.Inappropriate or ModerationReason.Other => true,
        ModerationReason.Unrelated => photoRejection,
        ModerationReason.Harassment or ModerationReason.Misleading => !photoRejection,
        _ => false,
    };

    public static bool TryNormalizeNote(ModerationReason reason, string? note, out string? normalized)
    {
        normalized = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return normalized is null ? reason != ModerationReason.Other : normalized.Length <= MaxNoteLength;
    }

    // Recount after reporting, dismissing or reopening. Only an explicit restore can undo removal.
    public static ModerationStatus ForOpenReports(ModerationStatus current, int openCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(openCount);
        if (current == ModerationStatus.Removed) return ModerationStatus.Removed;
        return openCount >= AutoHideThreshold ? ModerationStatus.AutoHidden : ModerationStatus.Active;
    }

    // The caller must also verify this is still the current decision on the target.
    public static ModerationActionKind? ReversalFor(ModerationActionKind decision) => decision switch
    {
        ModerationActionKind.ApprovePhoto or ModerationActionKind.RejectPhoto => ModerationActionKind.ReturnToReview,
        ModerationActionKind.Remove => ModerationActionKind.Restore,
        ModerationActionKind.Dismiss => ModerationActionKind.Reopen,
        ModerationActionKind.Ban => ModerationActionKind.Unban,
        _ => null,
    };

    public static bool CanReturnToReview(PostState post, ModerationActionKind decision, bool samePhoto)
    {
        if (!samePhoto || !post.IsActiveAndValid) return false;
        return decision switch
        {
            ModerationActionKind.ApprovePhoto => post.ImageReviewStatus == ImageReviewStatus.Approved,
            ModerationActionKind.RejectPhoto => post.ImageReviewStatus == ImageReviewStatus.Rejected,
            _ => false,
        };
    }
}
