using TightLines.Core.Enums;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

internal static class PostQueries
{
    // SQL counterpart of PostVisibilityRules. Apply before projecting details, images or feed pages.
    public static IQueryable<Post> VisiblePosts(this AppDbContext db, int? viewerId)
    {
        var active = db.Posts.Where(p => p.ModerationStatus == ModerationStatus.Active);
        if (viewerId is not int id)
        {
            return active.Where(p => p.Visibility == VisibilityLevel.Public &&
                (p.ImageKey == null || p.ImageReviewStatus == ImageReviewStatus.Approved));
        }

        var blocked = db.BlockedInEitherDirection(id);
        var followed = db.Follows.Where(f => f.FollowerId == id).Select(f => f.FolloweeId);
        var friends = db.Friendships
            .Where(f => f.Status == FriendshipStatus.Accepted && (f.RequesterId == id || f.AddresseeId == id))
            .Select(f => f.RequesterId == id ? f.AddresseeId : f.RequesterId);

        // The post constraint covers review states. A temporary audience also needs a known profile level.
        var levels = Enum.GetValues<VisibilityLevel>();
        return from post in active
               where !blocked.Contains(post.AuthorId)
               let awaitingApproval = post.ImageReviewStatus == ImageReviewStatus.Pending ||
                                      post.ImageReviewStatus == ImageReviewStatus.Rejected
               where !awaitingApproval || levels.Contains(post.Author.ProfileVisibility)
               let temporaryAudience = post.Author.ProfileVisibility == VisibilityLevel.Public
                   ? VisibilityLevel.Followers
                   : post.Author.ProfileVisibility
               let audience = awaitingApproval ? temporaryAudience : post.Visibility
               where post.AuthorId == id ||
                     audience == VisibilityLevel.Public ||
                     (audience == VisibilityLevel.Followers && followed.Contains(post.AuthorId)) ||
                     ((audience == VisibilityLevel.Friends || audience == VisibilityLevel.Followers) &&
                         friends.Contains(post.AuthorId))
               select post;
    }
}
