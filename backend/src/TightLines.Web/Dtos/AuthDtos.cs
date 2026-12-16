using System.ComponentModel.DataAnnotations;

namespace TightLines.Web.Dtos;

public sealed record RegisterRequest(
    [Required, StringLength(20, MinimumLength = 3)]
    [RegularExpression(RegisterRequest.HandlePattern, ErrorMessage = "Handle may only contain letters, numbers, hyphens, and underscores.")]
    string Handle,

    [Required, EmailAddress, StringLength(256)]
    string Email,

    [Required, StringLength(128, MinimumLength = 8)]
    string Password)
{
    public const string HandlePattern = @"^[a-zA-Z0-9_-]+$";
}

public sealed record LoginRequest(
    [Required, EmailAddress]
    string Email,

    [Required]
    string Password,

    bool RememberMe = false);

public sealed record AuthUserResponse(
    int Id,
    string Handle,
    string DisplayName,
    string Email,
    IReadOnlyList<string> Roles);
