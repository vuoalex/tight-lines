using System.ComponentModel.DataAnnotations;
using TightLines.Core.Enums;
using TightLines.Core.Social;

namespace TightLines.Web.Dtos;

/// <summary>
/// A user's profile as the viewer may see it. When <see cref="IsRestricted"/> is true,
/// <see cref="Bio"/>, <see cref="CreatedAt"/> and <see cref="ProfileVisibility"/> are null.
/// <see cref="ProfileVisibility"/> is only ever set for the owner.
/// </summary>
public sealed record ProfileResponse(
    int Id,
    string Handle,
    string DisplayName,
    string? AvatarUrl,
    bool IsOwner,
    bool IsRestricted,
    string? Bio,
    DateTimeOffset? CreatedAt,
    VisibilityLevel? ProfileVisibility,
    ProfileRelationship? Relationship);

public sealed record ProfileRelationship(bool IsFollowing, bool CanFollow, FriendshipState FriendshipState);

public sealed record UpdateProfileRequest(
    [Required, StringLength(32, MinimumLength = 1)]
    string DisplayName,

    [StringLength(500)]
    string? Bio,

    [Required]
    VisibilityLevel? ProfileVisibility);
