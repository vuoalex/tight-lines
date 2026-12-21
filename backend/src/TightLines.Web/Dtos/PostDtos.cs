using System.Text.Json.Serialization;
using TightLines.Core.Enums;

namespace TightLines.Web.Dtos;

public sealed record PostResponse(
    int Id,
    SocialUser Author,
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
