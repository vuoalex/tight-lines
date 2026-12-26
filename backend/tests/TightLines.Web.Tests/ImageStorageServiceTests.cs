using TightLines.Web.Services;

namespace TightLines.Web.Tests;

// xUnit creates a new instance per test, so every test gets its own empty temp folder.
public sealed class ImageStorageServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tightlines-storage-" + Guid.NewGuid());
    private readonly ImageStorageService _storage;

    public ImageStorageServiceTests() => _storage = new ImageStorageService(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../secret.txt")]
    [InlineData("/etc/passwd")]
    public async Task InvalidKeys_AreRejected(string key)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.OpenReadAsync(key));
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.DeleteAsync(key));
    }
}
