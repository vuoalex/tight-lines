using TightLines.Core.Enums;

namespace TightLines.Core.Posts;

/// <summary>Stored post fields used by the visibility and image review rules.</summary>
public readonly record struct PostState(
    VisibilityLevel Visibility,
    bool HasImage,
    ImageReviewStatus ImageReviewStatus,
    ModerationStatus ModerationStatus)
{
    // Both reading and editing require an active post with a consistent review state.
    internal bool IsActiveAndValid =>
        ModerationStatus == ModerationStatus.Active &&
        Enum.IsDefined(Visibility) &&
        (HasImage && Visibility == VisibilityLevel.Public
            ? ImageReviewStatus is ImageReviewStatus.Pending or ImageReviewStatus.Approved or ImageReviewStatus.Rejected
            : ImageReviewStatus == ImageReviewStatus.NotRequired);
}
