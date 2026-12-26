using TightLines.Core.Enums;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

internal static class InteractionQueries
{
    /// <summary>
    /// Likes whose member may be named to this viewer: their own, or by someone whose full profile they can open.
    /// Every other like counts anonymously. Check access to the post separately.
    /// </summary>
    // SQL counterpart of VisibilityRules.CanView for the liker's profile.
    public static IQueryable<Like> IdentifiableLikes(this AppDbContext db, int? viewerId)
    {
        if (viewerId is not int id)
        {
            return db.Likes.Where(l => l.User.ProfileVisibility == VisibilityLevel.Public);
        }

        var blocked = db.BlockedInEitherDirection(id);
        var followed = db.FollowedBy(id);
        var friends = db.FriendsOf(id);
        return from like in db.Likes
               let level = like.User.ProfileVisibility
               where like.UserId == id ||
                     (!blocked.Contains(like.UserId) &&
                         (level == VisibilityLevel.Public ||
                          (level == VisibilityLevel.Followers && followed.Contains(like.UserId)) ||
                          ((level == VisibilityLevel.Friends || level == VisibilityLevel.Followers) &&
                              friends.Contains(like.UserId))))
               select like;
    }
}
