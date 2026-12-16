using TightLines.Core.Enums;

namespace TightLines.Core.Social;

public enum FriendshipState
{
    None,
    OutgoingPending,
    IncomingPending,
    Friends
}

public enum FriendshipAction
{
    Request,
    Accept,
    Cancel,
    Decline,
    Unfriend
}

public enum FriendshipDecision
{
    Conflict,
    Blocked,
    NoChange,
    SendRequest,
    AcceptRequest,
    Remove
}

public static class FriendshipRules
{
    public static FriendshipState GetState(FriendshipStatus? status, bool isRequester)
    {
        return status switch
        {
            null => FriendshipState.None,
            FriendshipStatus.Pending => isRequester ? FriendshipState.OutgoingPending : FriendshipState.IncomingPending,
            FriendshipStatus.Accepted => FriendshipState.Friends,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown friendship status."),
        };
    }

    public static FriendshipDecision Decide(FriendshipState state, FriendshipAction action, bool isBlocked)
    {
        if (isBlocked)
        {
            return FriendshipDecision.Blocked;
        }

        return (state, action) switch
        {
            (FriendshipState.None, FriendshipAction.Request) => FriendshipDecision.SendRequest,
            (FriendshipState.OutgoingPending, FriendshipAction.Request) => FriendshipDecision.NoChange,
            (FriendshipState.OutgoingPending, FriendshipAction.Cancel) => FriendshipDecision.Remove,

            (FriendshipState.IncomingPending, FriendshipAction.Request or FriendshipAction.Accept)
                => FriendshipDecision.AcceptRequest,
            (FriendshipState.IncomingPending, FriendshipAction.Decline) => FriendshipDecision.Remove,

            (FriendshipState.Friends, FriendshipAction.Request or FriendshipAction.Accept) => FriendshipDecision.NoChange,
            (FriendshipState.Friends, FriendshipAction.Unfriend) => FriendshipDecision.Remove,
            _ => FriendshipDecision.Conflict,
        };
    }
}
