using TightLines.Core.Enums;

namespace TightLines.Core.Visibility;

/// <summary>
/// Who may view a profile or post at a given <see cref="VisibilityLevel"/>.
/// Precedence: owner always → block (either direction) never → level hierarchy
/// <c>Private &lt; Friends &lt; Followers &lt; Public</c>, where each level widens the audience.
/// </summary>
public static class VisibilityRules
{
    public static bool CanView(VisibilityLevel level, ViewerRelation viewer)
    {
        if (viewer.IsOwner)
        {
            return true;
        }

        if (viewer.IsBlocked)
        {
            return false;
        }

        return level switch
        {
            VisibilityLevel.Public => true,
            VisibilityLevel.Followers => viewer.IsFollower || viewer.IsFriend,
            VisibilityLevel.Friends => viewer.IsFriend,
            VisibilityLevel.Private => false,
            _ => false, // undefined value: fail closed
        };
    }
}
