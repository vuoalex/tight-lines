using TightLines.Core.Enums;

namespace TightLines.Core.Social;

public enum FollowDecision
{
    Denied,
    Blocked,
    AlreadyFollowing,
    Follow
}

public static class FollowRules
{
    /// <summary>
    /// Evaluates a follow request between distinct members. Only Follow enables a new follow.
    /// </summary>
    public static FollowDecision Decide(VisibilityLevel profileVisibility, bool isFollowing, bool isBlocked)
    {
        if (isBlocked)
        {
            return FollowDecision.Blocked;
        }

        if (isFollowing)
        {
            return FollowDecision.AlreadyFollowing;
        }

        return profileVisibility switch
        {
            VisibilityLevel.Public or VisibilityLevel.Followers or VisibilityLevel.Friends => FollowDecision.Follow,
            _ => FollowDecision.Denied,
        };
    }
}
