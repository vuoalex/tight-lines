using Microsoft.AspNetCore.Identity;
using TightLines.Core.Enums;

namespace TightLines.Web.Data.Entities;

public class AppUser : IdentityUser<int>
{
    public string Handle { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public string? AvatarKey { get; set; }
    public VisibilityLevel ProfileVisibility { get; set; } = VisibilityLevel.Public;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
