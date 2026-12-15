namespace TightLines.Core.Visibility;

/// <summary>
/// How a viewer relates to the owner of a profile or post. A guest (not signed in) is <c>default</c>.
/// </summary>
/// <param name="IsOwner">The viewer owns the content.</param>
/// <param name="IsFriend">An accepted friendship exists (a pending request does not count).</param>
/// <param name="IsFollower">The viewer follows the owner.</param>
/// <param name="IsBlocked">A block exists in either direction between viewer and owner.</param>
public readonly record struct ViewerRelation(bool IsOwner, bool IsFriend, bool IsFollower, bool IsBlocked)
{
    public static ViewerRelation Guest => default;

    public static ViewerRelation Owner => new(IsOwner: true, IsFriend: false, IsFollower: false, IsBlocked: false);
}
