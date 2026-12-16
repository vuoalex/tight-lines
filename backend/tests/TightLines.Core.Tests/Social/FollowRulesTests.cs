using TightLines.Core.Enums;
using TightLines.Core.Social;

namespace TightLines.Core.Tests.Social;

public class FollowRulesTests
{
    [Theory]
    [InlineData(VisibilityLevel.Public, FollowDecision.Follow)]
    [InlineData(VisibilityLevel.Followers, FollowDecision.Follow)]
    [InlineData(VisibilityLevel.Friends, FollowDecision.Follow)]
    [InlineData(VisibilityLevel.Private, FollowDecision.Denied)]
    [InlineData((VisibilityLevel)99, FollowDecision.Denied)]
    public void NewFollow_DependsOnTargetProfile(VisibilityLevel visibility, FollowDecision expected)
    {
        Assert.Equal(expected, FollowRules.Decide(visibility, isFollowing: false, isBlocked: false));
    }

    [Fact]
    public void ExistingFollow_IsUnchanged_EvenAfterGoingPrivate()
    {
        foreach (var visibility in Enum.GetValues<VisibilityLevel>())
        {
            Assert.Equal(FollowDecision.AlreadyFollowing,
                FollowRules.Decide(visibility, isFollowing: true, isBlocked: false));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Block_TakesPrecedenceOverVisibilityAndExistingFollow(bool isFollowing)
    {
        foreach (var visibility in Enum.GetValues<VisibilityLevel>())
        {
            Assert.Equal(FollowDecision.Blocked, FollowRules.Decide(visibility, isFollowing, isBlocked: true));
        }
    }
}
