using System.Text.Json.Serialization;
using TightLines.Core.Enums;

namespace TightLines.Web.Dtos;

/// <summary>Avatars are public at every profile level, so any viewer of the post may have the URL.</summary>
public sealed record PostAuthor(int Id, string Handle, string DisplayName, string? AvatarUrl);

/// <summary><see cref="NextCursor"/> is null on the last page.</summary>
public sealed record PostPage(PostResponse[] Items, string? NextCursor);

public sealed record PostResponse(
    int Id,
    PostAuthor Author,
    bool IsOwner,
    string Text,
    VisibilityLevel Visibility,
    string? Species,
    decimal? Weight,
    string? Location,
    DateOnly? CatchDate,
    string? ImageUrl,
    string? ImageAltText,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImageReviewStatus? ImageReviewStatus);
