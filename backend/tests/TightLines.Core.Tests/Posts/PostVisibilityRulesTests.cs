using TightLines.Core.Enums;
using TightLines.Core.Posts;
using TightLines.Core.Visibility;

namespace TightLines.Core.Tests.Posts;

public class PostVisibilityRulesTests
{
    private static readonly ViewerRelation _follower = new() { IsFollower = true };
    private static readonly ViewerRelation _friend = new() { IsFriend = true };
    private static readonly ViewerRelation _friendAndFollower = new() { IsFriend = true, IsFollower = true };

    [Theory]
    [InlineData(VisibilityLevel.Private, false, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Private, true, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Friends, false, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Friends, true, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Followers, false, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Followers, true, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Public, false, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Public, true, ImageReviewStatus.Approved)]
    public void ReleasedPost_UsesItsOwnAudience_RegardlessOfProfile(
        VisibilityLevel visibility, bool hasImage, ImageReviewStatus review)
    {
        var post = new PostState(visibility, hasImage, review, ModerationStatus.Active);

        foreach (var profile in Enum.GetValues<VisibilityLevel>())
        {
            AssertAudience(post, profile, visibility);
        }
    }

    [Theory]
    [InlineData(ImageReviewStatus.Pending)]
    [InlineData(ImageReviewStatus.Rejected)]
    public void UnreleasedPublicImage_FollowsCurrentProfile_CappedAtFollowers(ImageReviewStatus review)
    {
        var post = new PostState(VisibilityLevel.Public, true, review, ModerationStatus.Active);

        AssertAudience(post, VisibilityLevel.Private, VisibilityLevel.Private);
        AssertAudience(post, VisibilityLevel.Friends, VisibilityLevel.Friends);
        AssertAudience(post, VisibilityLevel.Followers, VisibilityLevel.Followers);
        AssertAudience(post, VisibilityLevel.Public, VisibilityLevel.Followers);
    }

    [Theory]
    [InlineData(ModerationStatus.AutoHidden)]
    [InlineData(ModerationStatus.Removed)]
    [InlineData((ModerationStatus)99)]
    public void Moderation_OverridesPublicAccessAndOwnership(ModerationStatus moderation)
    {
        var post = new PostState(VisibilityLevel.Public, true, ImageReviewStatus.Approved, moderation);

        Assert.False(PostVisibilityRules.CanView(post, VisibilityLevel.Public, ViewerRelation.Owner));
        Assert.False(PostVisibilityRules.CanView(post, VisibilityLevel.Public, ViewerRelation.Guest));
    }

    [Theory]
    [InlineData(VisibilityLevel.Public, true, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Public, false, ImageReviewStatus.Approved)]
    [InlineData(VisibilityLevel.Public, false, ImageReviewStatus.Pending)]
    [InlineData(VisibilityLevel.Public, false, ImageReviewStatus.Rejected)]
    [InlineData(VisibilityLevel.Followers, true, ImageReviewStatus.Approved)]
    [InlineData(VisibilityLevel.Friends, true, ImageReviewStatus.Pending)]
    [InlineData(VisibilityLevel.Private, true, ImageReviewStatus.Rejected)]
    [InlineData(VisibilityLevel.Public, true, (ImageReviewStatus)99)]
    [InlineData((VisibilityLevel)99, false, ImageReviewStatus.NotRequired)]
    public void InconsistentState_DeniesAccessEvenToOwner(
        VisibilityLevel visibility, bool hasImage, ImageReviewStatus review)
    {
        var post = new PostState(visibility, hasImage, review, ModerationStatus.Active);

        Assert.False(PostVisibilityRules.CanView(post, VisibilityLevel.Public, ViewerRelation.Owner));
        Assert.False(PostVisibilityRules.CanView(post, VisibilityLevel.Public, _friendAndFollower));
    }

    private static void AssertAudience(PostState post, VisibilityLevel profile, VisibilityLevel expected)
    {
        // Guest, unrelated member and pending friend all have the same relation to the author.
        ViewerRelation[] viewers = [ViewerRelation.Owner, ViewerRelation.Guest, _friend, _follower, _friendAndFollower];
        foreach (var viewer in viewers)
        {
            Assert.Equal(VisibilityRules.CanView(expected, viewer), PostVisibilityRules.CanView(post, profile, viewer));
        }

        // IsBlocked means either party blocked the other, even if a stale relationship is present.
        Assert.False(PostVisibilityRules.CanView(post, profile, _friendAndFollower with { IsBlocked = true }));
    }
}
