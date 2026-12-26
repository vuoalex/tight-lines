namespace TightLines.Web.Data.Entities;

public class Like
{
    public int PostId { get; set; }
    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
