using TightLines.Core.Enums;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Data;

internal static class SocialQueries
{
    // Use this in visibility checks. The settings list only shows the actor's own outgoing blocks.
    public static IQueryable<int> BlockedInEitherDirection(this AppDbContext db, int userId) =>
        db.Blocks
            .Where(b => b.BlockerId == userId || b.BlockedId == userId)
            .Select(b => b.BlockerId == userId ? b.BlockedId : b.BlockerId);

    public static IQueryable<int> FollowedBy(this AppDbContext db, int userId) =>
        db.Follows.Where(f => f.FollowerId == userId).Select(f => f.FolloweeId);

    /// <summary>Accepted friends only. A pending request grants nothing.</summary>
    public static IQueryable<int> FriendsOf(this AppDbContext db, int userId) =>
        db.Friendships
            .Where(f => f.Status == FriendshipStatus.Accepted && (f.RequesterId == userId || f.AddresseeId == userId))
            .Select(f => f.RequesterId == userId ? f.AddresseeId : f.RequesterId);

    public static IQueryable<Friendship> FriendshipsBetween(this AppDbContext db, int first, int second) =>
        db.Friendships.Where(f =>
            (f.RequesterId == first && f.AddresseeId == second) ||
            (f.RequesterId == second && f.AddresseeId == first));
}
