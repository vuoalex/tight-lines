using TightLines.Core.Enums;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

internal static class InteractionQueries
{
    // Blocks hide the name but keep the like. Bans exclude it from counts as well.
    public static IQueryable<Like> ActiveLikes(this AppDbContext db) =>
        db.Likes.Where(l => !l.User.IsBanned);

    /// <summary>
    /// Likes whose member may be named to this viewer: their own, or by someone whose full profile they can open.
    /// Every other like counts anonymously. Check access to the post separately.
    /// </summary>
    // SQL counterpart of VisibilityRules.CanView for the liker's profile.
    public static IQueryable<Like> IdentifiableLikes(this AppDbContext db, int? viewerId)
    {
        if (viewerId is not int id)
        {
            return db.ActiveLikes().Where(l => l.User.ProfileVisibility == VisibilityLevel.Public);
        }

        var blocked = db.BlockedInEitherDirection(id);
        var followed = db.FollowedBy(id);
        var friends = db.FriendsOf(id);
        return from like in db.ActiveLikes()
               let level = like.User.ProfileVisibility
               where like.UserId == id ||
                     (!blocked.Contains(like.UserId) &&
                         (level == VisibilityLevel.Public ||
                          (level == VisibilityLevel.Followers && followed.Contains(like.UserId)) ||
                          ((level == VisibilityLevel.Friends || level == VisibilityLevel.Followers) &&
                              friends.Contains(like.UserId))))
               select like;
    }

    /// <summary>
    /// Comments this viewer may see. Use it for lists, counts and deletion alike, so that they always agree.
    /// Check access to the post separately.
    /// </summary>
    public static IQueryable<Comment> VisibleComments(this AppDbContext db, int? viewerId)
    {
        // A block with the post owner hides the comment from everyone. Otherwise a commenter could block the owner
        // to keep a comment on the post that the owner can neither see nor delete.
        var comments = db.Comments
            .Where(c => c.ModerationStatus == ModerationStatus.Active && !c.Author.IsBanned)
            .Where(c => !db.Blocks.Any(b =>
                (b.BlockerId == c.AuthorId && b.BlockedId == c.Post.AuthorId) ||
                (b.BlockerId == c.Post.AuthorId && b.BlockedId == c.AuthorId)));
        if (viewerId is not int id)
        {
            return comments;
        }

        var blocked = db.BlockedInEitherDirection(id);
        return comments.Where(c => !blocked.Contains(c.AuthorId));
    }
}
