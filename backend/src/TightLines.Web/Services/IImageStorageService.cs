namespace TightLines.Web.Services;

/// <summary>
/// Stores user-uploaded images outside wwwroot (under Storage:UploadsPath).
/// Images must only be served through visibility-checked endpoints.
/// </summary>
public interface IImageStorageService
{
    Task<string> SaveAsync(Stream content, string extension, CancellationToken cancellationToken = default);
    Task<Stream?> OpenReadAsync(string key);
    Task DeleteAsync(string key);
}
