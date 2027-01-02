using TightLines.Core.Enums;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Dtos;

// Shared by photo review and reported post details. Keep storage keys and Identity fields private.
internal sealed record AdminPost(
    int Id, SocialUser Author, bool IsBanned, ModerationStatus ModerationStatus,
    string Text, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, int Version,
    VisibilityLevel Visibility, ImageReviewStatus ImageReviewStatus,
    string? ImageUrl, string? ImageAltText, string? Location, DateOnly? EventDate, string? Species, decimal? Weight)
{
    public static AdminPost From(Post post) => new(
        post.Id, new SocialUser(post.AuthorId, post.Author.UserName!, post.Author.DisplayName),
        post.Author.IsBanned, post.ModerationStatus, post.Text, post.CreatedAt, post.UpdatedAt, post.Version,
        post.Visibility, post.ImageReviewStatus,
        post.ImageKey is null ? null : $"/api/admin/images/{post.Id}?version={post.Version}",
        post.ImageAltText, post.Location, post.EventDate, post.Species, post.Weight);
}
