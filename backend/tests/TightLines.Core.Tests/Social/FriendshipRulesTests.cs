using TightLines.Core.Enums;
using TightLines.Core.Social;

namespace TightLines.Core.Tests.Social;

public class FriendshipRulesTests
{
    [Theory]
    [InlineData(null, false, FriendshipState.None)]
    [InlineData(FriendshipStatus.Pending, true, FriendshipState.OutgoingPending)]
    [InlineData(FriendshipStatus.Pending, false, FriendshipState.IncomingPending)]
    [InlineData(FriendshipStatus.Accepted, true, FriendshipState.Friends)]
    [InlineData(FriendshipStatus.Accepted, false, FriendshipState.Friends)]
    public void GetState_UsesActorsPerspective(FriendshipStatus? status, bool isRequester, FriendshipState expected)
    {
        Assert.Equal(expected, FriendshipRules.GetState(status, isRequester));
    }

    [Theory]
    [InlineData(FriendshipState.None, FriendshipAction.Request, FriendshipDecision.SendRequest)]
    [InlineData(FriendshipState.OutgoingPending, FriendshipAction.Request, FriendshipDecision.NoChange)]
    [InlineData(FriendshipState.IncomingPending, FriendshipAction.Request, FriendshipDecision.AcceptRequest)]
    [InlineData(FriendshipState.IncomingPending, FriendshipAction.Accept, FriendshipDecision.AcceptRequest)]
    [InlineData(FriendshipState.OutgoingPending, FriendshipAction.Cancel, FriendshipDecision.Remove)]
    [InlineData(FriendshipState.IncomingPending, FriendshipAction.Decline, FriendshipDecision.Remove)]
    [InlineData(FriendshipState.Friends, FriendshipAction.Request, FriendshipDecision.NoChange)]
    [InlineData(FriendshipState.Friends, FriendshipAction.Accept, FriendshipDecision.NoChange)]
    [InlineData(FriendshipState.Friends, FriendshipAction.Unfriend, FriendshipDecision.Remove)]
    public void Decide_HandlesValidTransitions(FriendshipState state, FriendshipAction action, FriendshipDecision expected)
    {
        Assert.Equal(expected, FriendshipRules.Decide(state, action, isBlocked: false));
    }

    [Theory]
    [InlineData(FriendshipState.None, FriendshipAction.Accept)]
    [InlineData(FriendshipState.None, FriendshipAction.Cancel)]
    [InlineData(FriendshipState.None, FriendshipAction.Decline)]
    [InlineData(FriendshipState.None, FriendshipAction.Unfriend)]
    [InlineData(FriendshipState.OutgoingPending, FriendshipAction.Accept)]
    [InlineData(FriendshipState.OutgoingPending, FriendshipAction.Decline)]
    [InlineData(FriendshipState.OutgoingPending, FriendshipAction.Unfriend)]
    [InlineData(FriendshipState.IncomingPending, FriendshipAction.Cancel)]
    [InlineData(FriendshipState.IncomingPending, FriendshipAction.Unfriend)]
    [InlineData(FriendshipState.Friends, FriendshipAction.Cancel)]
    [InlineData(FriendshipState.Friends, FriendshipAction.Decline)]
    public void Decide_RejectsInvalidOrStaleActions(FriendshipState state, FriendshipAction action)
    {
        Assert.Equal(FriendshipDecision.Conflict, FriendshipRules.Decide(state, action, isBlocked: false));
    }

    [Fact]
    public void Block_TakesPrecedenceOverEveryTransition()
    {
        foreach (var state in Enum.GetValues<FriendshipState>())
        {
            foreach (var action in Enum.GetValues<FriendshipAction>())
            {
                Assert.Equal(FriendshipDecision.Blocked, FriendshipRules.Decide(state, action, isBlocked: true));
            }
        }
    }
}
