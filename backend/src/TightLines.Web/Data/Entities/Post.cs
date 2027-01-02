using TightLines.Core.Enums;
using TightLines.Core.Posts;

namespace TightLines.Web.Data.Entities;

public class Post
{
    public const int MaxTextLength = 2000;
    public const int MaxSpeciesLength = 80;
    public const int MaxLocationLength = 120;
    public const int MaxAltTextLength = 250;

    public int Id { get; set; }
    public int AuthorId { get; set; }
    public AppUser Author { get; set; } = null!;
    public string Text { get; set; } = string.Empty;
    public VisibilityLevel Visibility { get; set; }
    public string? Species { get; set; }
    public decimal? Weight { get; set; }
    public string? Location { get; set; }
    public DateOnly? EventDate { get; set; }
    public string? ImageKey { get; set; }
    public string? ImageAltText { get; set; }
    public ImageReviewStatus ImageReviewStatus { get; set; }
    public int? ImageRejectionId { get; set; }
    public ModerationStatus ModerationStatus { get; set; } = ModerationStatus.Active;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
    public int Version { get; set; } = 1;

    public PostState State => new(Visibility, ImageKey is not null, ImageReviewStatus, ModerationStatus);
}
