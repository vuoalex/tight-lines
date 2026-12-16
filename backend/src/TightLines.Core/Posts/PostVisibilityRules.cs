using TightLines.Core.Enums;
using TightLines.Core.Visibility;

namespace TightLines.Core.Posts;

public static class PostVisibilityRules
{
    /// <summary>Applies to both the post and its photo on ordinary member and guest routes.</summary>
    public static bool CanView(PostState post, VisibilityLevel profileVisibility, ViewerRelation viewer)
    {
        if (!post.IsActiveAndValid)
        {
            return false;
        }

        var audience = post.Visibility;
        if (post.ImageReviewStatus is ImageReviewStatus.Pending or ImageReviewStatus.Rejected)
        {
            if (!Enum.IsDefined(profileVisibility))
            {
                return false;
            }

            // Until approval, follow the current profile audience but never allow guest access.
            audience = profileVisibility == VisibilityLevel.Public ? VisibilityLevel.Followers : profileVisibility;
        }

        return VisibilityRules.CanView(audience, viewer);
    }
}
