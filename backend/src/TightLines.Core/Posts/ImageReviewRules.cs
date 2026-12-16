using TightLines.Core.Enums;

namespace TightLines.Core.Posts;

public enum ImageAction
{
    Keep,
    Replace,
    Remove
}

public static class ImageReviewRules
{
    public static ImageReviewStatus ForCreate(VisibilityLevel visibility, bool hasImage)
    {
        if (!Enum.IsDefined(visibility))
        {
            throw new ArgumentOutOfRangeException(nameof(visibility));
        }

        return hasImage && visibility == VisibilityLevel.Public
            ? ImageReviewStatus.Pending
            : ImageReviewStatus.NotRequired;
    }

    /// <summary>Only the same photo staying Public can retain a previous review decision.</summary>
    public static ImageReviewStatus ForEdit(PostState post, VisibilityLevel visibility, ImageAction action)
    {
        if (!post.IsActiveAndValid)
        {
            throw new ArgumentException("Expected an active post with a valid image review status.", nameof(post));
        }

        return action switch
        {
            ImageAction.Keep when post.Visibility == VisibilityLevel.Public && visibility == VisibilityLevel.Public
                => post.ImageReviewStatus,
            ImageAction.Keep => ForCreate(visibility, post.HasImage),
            ImageAction.Replace => ForCreate(visibility, hasImage: true),
            ImageAction.Remove when post.HasImage => ForCreate(visibility, hasImage: false),
            ImageAction.Remove => throw new ArgumentException("There is no image to remove.", nameof(action)),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
    }
}
