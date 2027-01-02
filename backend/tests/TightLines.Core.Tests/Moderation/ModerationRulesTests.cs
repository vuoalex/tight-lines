using TightLines.Core.Enums;
using TightLines.Core.Moderation;
using TightLines.Core.Posts;

namespace TightLines.Core.Tests.Moderation;

public class ModerationRulesTests
{
    // Reports, removals and bans share one set of reasons. Photo rejection has a smaller set.
    [Theory]
    [InlineData(ModerationReason.Spam, true, true)]
    [InlineData(ModerationReason.Harassment, true, false)]
    [InlineData(ModerationReason.Unrelated, false, true)]
    [InlineData(null, false, false)]
    public void ReasonsDependOnTheDecision(ModerationReason? reason, bool forReport, bool forPhoto)
    {
        Assert.Equal(forReport, ModerationRules.IsValidReason(reason));
        Assert.Equal(forPhoto, ModerationRules.IsValidReason(reason, photoRejection: true));
    }

    [Fact]
    public void OnlyOtherRequiresAnExplanation()
    {
        Assert.True(ModerationRules.TryNormalizeNote(ModerationReason.Spam, null, out _));
        Assert.False(ModerationRules.TryNormalizeNote(ModerationReason.Other, "  ", out _));
        Assert.True(ModerationRules.TryNormalizeNote(ModerationReason.Other, "Offensive content", out _));
    }

    [Fact]
    public void OnlyOpenReportsCountTowardsAutomaticHiding()
    {
        const int threshold = ModerationRules.AutoHideThreshold;
        Assert.Equal(ModerationStatus.Active, ModerationRules.ForOpenReports(ModerationStatus.Active, threshold - 1));
        var hidden = ModerationRules.ForOpenReports(ModerationStatus.Active, threshold);
        Assert.Equal(ModerationStatus.AutoHidden, hidden);

        var dismissed = ModerationRules.ForOpenReports(hidden, 0);
        Assert.Equal(ModerationStatus.Active, dismissed);
        Assert.Equal(ModerationStatus.AutoHidden, ModerationRules.ForOpenReports(dismissed, threshold + 1));
        Assert.Equal(ModerationStatus.Removed, ModerationRules.ForOpenReports(ModerationStatus.Removed, 0));
    }

    [Fact]
    public void ReturningToReviewRequiresTheSamePhotoAndDecision()
    {
        var post = new PostState(VisibilityLevel.Public, true, ImageReviewStatus.Approved, ModerationStatus.Active);
        Assert.True(ModerationRules.CanReturnToReview(post, ModerationActionKind.ApprovePhoto, samePhoto: true));
        Assert.False(ModerationRules.CanReturnToReview(post, ModerationActionKind.ApprovePhoto, samePhoto: false));
        Assert.False(ModerationRules.CanReturnToReview(post, ModerationActionKind.RejectPhoto, samePhoto: true));

        var removed = post with { ModerationStatus = ModerationStatus.Removed };
        Assert.False(ModerationRules.CanReturnToReview(removed, ModerationActionKind.ApprovePhoto, samePhoto: true));
    }
}
