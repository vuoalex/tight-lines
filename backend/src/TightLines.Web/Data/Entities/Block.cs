namespace TightLines.Web.Data.Entities;

public class Block
{
    public int BlockerId { get; set; }
    public int BlockedId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
