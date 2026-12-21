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

internal static class ImageStorageExtensions
{
    public static async Task<string> SaveWebpAsync(this IImageStorageService storage,
        IFormFile file, ImagePurpose purpose, CancellationToken ct)
    {
        using var output = new MemoryStream();
        await ImageProcessor.WriteWebpAsync(file, purpose, output, ct);
        output.Position = 0;
        return await storage.SaveAsync(output, ".webp", ct);
    }

    public static async Task DeleteUnusedAsync(this IImageStorageService storage, string? key, ILogger logger)
    {
        if (key is null)
        {
            return;
        }

        try
        {
            await storage.DeleteAsync(key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete unused image {Key}", key);
        }
    }
}
