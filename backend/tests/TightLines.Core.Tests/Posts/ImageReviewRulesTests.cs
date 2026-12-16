using TightLines.Core.Enums;
using TightLines.Core.Posts;

namespace TightLines.Core.Tests.Posts;

public class ImageReviewRulesTests
{
    [Theory]
    [InlineData(VisibilityLevel.Private, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Friends, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Followers, ImageReviewStatus.NotRequired)]
    [InlineData(VisibilityLevel.Public, ImageReviewStatus.Pending)]
    public void OnlyNewPublicImagesRequireReview(VisibilityLevel visibility, ImageReviewStatus withImage)
    {
        var textOnly = new PostState(visibility, false, ImageReviewStatus.NotRequired, ModerationStatus.Active);

        Assert.Equal(ImageReviewStatus.NotRequired, ImageReviewRules.ForCreate(visibility, hasImage: false));
        Assert.Equal(withImage, ImageReviewRules.ForCreate(visibility, hasImage: true));
        Assert.Equal(ImageReviewStatus.NotRequired, ImageReviewRules.ForEdit(textOnly, visibility, ImageAction.Keep));
        Assert.Equal(withImage, ImageReviewRules.ForEdit(textOnly, visibility, ImageAction.Replace));
    }

    [Theory]
    [InlineData(ImageReviewStatus.Pending)]
    [InlineData(ImageReviewStatus.Approved)]
    [InlineData(ImageReviewStatus.Rejected)]
    public void StayingPublic_OnlyKeepingTheSameImagePreservesReview(ImageReviewStatus review)
    {
        var post = new PostState(VisibilityLevel.Public, true, review, ModerationStatus.Active);

        Assert.Equal(review, ImageReviewRules.ForEdit(post, VisibilityLevel.Public, ImageAction.Keep));
        Assert.Equal(ImageReviewStatus.Pending, ImageReviewRules.ForEdit(post, VisibilityLevel.Public, ImageAction.Replace));
        Assert.Equal(ImageReviewStatus.NotRequired, ImageReviewRules.ForEdit(post, VisibilityLevel.Public, ImageAction.Remove));
    }

    [Theory]
    [InlineData(VisibilityLevel.Private)]
    [InlineData(VisibilityLevel.Friends)]
    [InlineData(VisibilityLevel.Followers)]
    public void LeavingPublic_ClearsReview_AndReturningRequiresFreshReview(VisibilityLevel narrower)
    {
        ImageReviewStatus[] reviews = [ImageReviewStatus.Approved, ImageReviewStatus.Pending, ImageReviewStatus.Rejected];
        foreach (var review in reviews)
        {
            var post = new PostState(VisibilityLevel.Public, true, review, ModerationStatus.Active);
            Assert.Equal(ImageReviewStatus.NotRequired, ImageReviewRules.ForEdit(post, narrower, ImageAction.Keep));
            Assert.Equal(ImageReviewStatus.NotRequired, ImageReviewRules.ForEdit(post, narrower, ImageAction.Replace));
        }

        var restricted = new PostState(narrower, true, ImageReviewStatus.NotRequired, ModerationStatus.Active);
        Assert.Equal(ImageReviewStatus.NotRequired, ImageReviewRules.ForEdit(restricted, narrower, ImageAction.Keep));
        Assert.Equal(ImageReviewStatus.Pending,
            ImageReviewRules.ForEdit(restricted, VisibilityLevel.Public, ImageAction.Keep));
    }

    [Fact]
    public void RemovingANonexistentImage_IsInvalid()
    {
        var post = new PostState(VisibilityLevel.Private, false, ImageReviewStatus.NotRequired, ModerationStatus.Active);

        Assert.Throws<ArgumentException>(() => ImageReviewRules.ForEdit(post, VisibilityLevel.Public, ImageAction.Remove));
    }

    [Fact]
    public void InvalidStoredReview_CannotCarryOverToAnEdit()
    {
        var post = new PostState(VisibilityLevel.Friends, true, ImageReviewStatus.Approved, ModerationStatus.Active);

        Assert.Throws<ArgumentException>(() => ImageReviewRules.ForEdit(post, VisibilityLevel.Public, ImageAction.Keep));
    }

    [Theory]
    [InlineData(ModerationStatus.AutoHidden)]
    [InlineData(ModerationStatus.Removed)]
    public void OnlyActivePostsCanBeEdited(ModerationStatus moderation)
    {
        var post = new PostState(VisibilityLevel.Public, true, ImageReviewStatus.Approved, moderation);

        Assert.Throws<ArgumentException>(() => ImageReviewRules.ForEdit(post, VisibilityLevel.Public, ImageAction.Replace));
    }

    [Fact]
    public void UnknownInput_CannotBypassReview()
    {
        var post = new PostState(VisibilityLevel.Public, true, ImageReviewStatus.Approved, ModerationStatus.Active);

        Assert.Throws<ArgumentOutOfRangeException>(() => ImageReviewRules.ForCreate((VisibilityLevel)99, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageReviewRules.ForEdit(post, (VisibilityLevel)99, ImageAction.Keep));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageReviewRules.ForEdit(post, VisibilityLevel.Public, (ImageAction)99));
    }
}
