using TightLines.Core.Enums;

namespace TightLines.Web.Data.Entities;

public class Comment
{
    public const int MaxBodyLength = 1000;

    public int Id { get; set; }
    public int PostId { get; set; }
    public Post Post { get; set; } = null!;
    public int AuthorId { get; set; }
    public AppUser Author { get; set; } = null!;
    public string Body { get; set; } = string.Empty;
    public ModerationStatus ModerationStatus { get; set; } = ModerationStatus.Active;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
