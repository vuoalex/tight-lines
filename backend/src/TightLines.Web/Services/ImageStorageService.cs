namespace TightLines.Web.Services;

/// <summary>
/// Stores files on disk under <c>rootPath</c>. Only handles bytes: callers must validate format and size before saving.
/// </summary>
public sealed class ImageStorageService : IImageStorageService
{
    private readonly string _root;

    public ImageStorageService(string rootPath)
    {
        _root = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(Stream content, string extension, CancellationToken cancellationToken = default)
    {
        var ext = extension.Trim().TrimStart('.').ToLowerInvariant();
        if (ext.Length == 0)
        {
            throw new ArgumentException("An extension is required.", nameof(extension));
        }

        var key = $"{Guid.NewGuid():N}.{ext}";
        var path = ResolvePath(key);

        try
        {
            await using var file = File.Create(path);
            await content.CopyToAsync(file, cancellationToken);
        }
        catch
        {
            // Don't leave a partial file behind if the copy fails/cancels.
            File.Delete(path);
            throw;
        }

        return key;
    }

    public Task<Stream?> OpenReadAsync(string key)
    {
        var path = ResolvePath(key);
        try
        {
            return Task.FromResult<Stream?>(File.OpenRead(path));
        }
        catch (FileNotFoundException)
        {
            // A replacement may have removed the file since the access check.
            return Task.FromResult<Stream?>(null);
        }
    }

    public Task DeleteAsync(string key)
    {
        File.Delete(ResolvePath(key));
        return Task.CompletedTask;
    }

    private string ResolvePath(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key is "." or ".." || key != Path.GetFileName(key))
        {
            throw new ArgumentException("Invalid storage key.", nameof(key));
        }
        return Path.Combine(_root, key);
    }
}
