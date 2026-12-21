using TightLines.Core.Enums;
using TightLines.Core.Visibility;

namespace TightLines.Core.Tests.Visibility;

public class VisibilityRulesTests
{
    // Named viewers keep the theory data readable in test output ("follower", "friend", etc.).
    private static readonly Dictionary<string, ViewerRelation> _viewers = new()
    {
        ["guest"] = ViewerRelation.Guest,
        ["follower"] = new(IsOwner: false, IsFriend: false, IsFollower: true, IsBlocked: false),
        ["friend"] = new(IsOwner: false, IsFriend: true, IsFollower: false, IsBlocked: false),
        ["follower+friend"] = new(IsOwner: false, IsFriend: true, IsFollower: true, IsBlocked: false),
        ["owner"] = ViewerRelation.Owner,
        ["blocked follower+friend"] = new(IsOwner: false, IsFriend: true, IsFollower: true, IsBlocked: true),
    };

    [Theory]
    // Every level includes the owner and blocked cases. Wider audiences retain all narrower ones.
    // Public: everyone except blocked viewers.
    [InlineData(VisibilityLevel.Public, "guest", true)]
    [InlineData(VisibilityLevel.Public, "follower", true)]
    [InlineData(VisibilityLevel.Public, "friend", true)]
    [InlineData(VisibilityLevel.Public, "follower+friend", true)]
    [InlineData(VisibilityLevel.Public, "owner", true)]
    [InlineData(VisibilityLevel.Public, "blocked follower+friend", false)]
    // Followers: followers and friends.
    [InlineData(VisibilityLevel.Followers, "guest", false)]
    [InlineData(VisibilityLevel.Followers, "follower", true)]
    [InlineData(VisibilityLevel.Followers, "friend", true)]
    [InlineData(VisibilityLevel.Followers, "follower+friend", true)]
    [InlineData(VisibilityLevel.Followers, "owner", true)]
    [InlineData(VisibilityLevel.Followers, "blocked follower+friend", false)]
    // Friends: friends only.
    [InlineData(VisibilityLevel.Friends, "guest", false)]
    [InlineData(VisibilityLevel.Friends, "follower", false)]
    [InlineData(VisibilityLevel.Friends, "friend", true)]
    [InlineData(VisibilityLevel.Friends, "follower+friend", true)]
    [InlineData(VisibilityLevel.Friends, "owner", true)]
    [InlineData(VisibilityLevel.Friends, "blocked follower+friend", false)]
    // Private: owner only.
    [InlineData(VisibilityLevel.Private, "guest", false)]
    [InlineData(VisibilityLevel.Private, "follower", false)]
    [InlineData(VisibilityLevel.Private, "friend", false)]
    [InlineData(VisibilityLevel.Private, "follower+friend", false)]
    [InlineData(VisibilityLevel.Private, "owner", true)]
    [InlineData(VisibilityLevel.Private, "blocked follower+friend", false)]
    public void CanView_FollowsTheVisibilityMatrix(VisibilityLevel level, string viewer, bool expected)
    {
        Assert.Equal(expected, VisibilityRules.CanView(level, _viewers[viewer]));
    }

    [Fact]
    public void UndefinedLevel_IsDenied_ForEveryoneButTheOwner()
    {
        const VisibilityLevel undefined = (VisibilityLevel)99;

        Assert.All(
            _viewers.Where(v => v.Key != "owner"),
            v => Assert.False(VisibilityRules.CanView(undefined, v.Value)));
    }
}
