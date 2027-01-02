using System.Text.Json.Serialization;
using TightLines.Core.Enums;

namespace TightLines.Web.Dtos;

/// <summary>Avatars are public at every profile level, so any viewer of the post may have the URL.</summary>
public sealed record PostAuthor(int Id, string Handle, string DisplayName, string? AvatarUrl);

/// <summary><see cref="NextCursor"/> is null on the last page.</summary>
public sealed record PostPage(PostResponse[] Items, string? NextCursor);

public sealed record ImageRejection(ModerationReason Reason, string? Note);

/// <summary><see cref="CommentCount"/> includes only the comments this viewer can see.</summary>
public sealed record PostResponse(
    int Id,
    PostAuthor Author,
    bool IsOwner,
    string Text,
    VisibilityLevel Visibility,
    string? Species,
    decimal? Weight,
    string? Location,
    DateOnly? EventDate,
    string? ImageUrl,
    string? ImageAltText,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    int LikeCount,
    bool LikedByMe,
    int CommentCount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImageReviewStatus? ImageReviewStatus,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImageRejection? ImageRejection);
