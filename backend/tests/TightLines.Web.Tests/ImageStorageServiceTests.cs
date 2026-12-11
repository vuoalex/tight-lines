using System.Text;
using TightLines.Web.Services;

namespace TightLines.Web.Tests;

// xUnit creates a new instance per test, so every test gets its own empty temp folder.
public sealed class ImageStorageServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tightlines-storage-" + Guid.NewGuid());
    private readonly ImageStorageService _storage;

    public ImageStorageServiceTests() => _storage = new ImageStorageService(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static MemoryStream TextStream(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task SaveAsync_ThenOpenReadAsync_ReturnsSameContent()
    {
        var key = await _storage.SaveAsync(TextStream("hello"), ".JPG");

        await using var stream = await _storage.OpenReadAsync(key);
        using var reader = new StreamReader(stream!);

        Assert.True(File.Exists(Path.Combine(_root, key)));
        Assert.EndsWith(".jpg", key);
        Assert.Equal("hello", await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task SaveAsync_WhenCanceled_LeavesNoFileBehind()
    {
        var canceled = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _storage.SaveAsync(TextStream("hello"), "jpg", canceled));

        Assert.Empty(Directory.GetFiles(_root));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../x")]
    public async Task SaveAsync_RejectsBadExtension(string extension)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.SaveAsync(TextStream("hello"), extension));

        Assert.Empty(Directory.GetFiles(_root));
    }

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

    [Fact]
    public async Task DeleteAsync_RemovesFile_AndCanBeCalledAgain()
    {
        var key = await _storage.SaveAsync(TextStream("hello"), "png");

        await _storage.DeleteAsync(key);
        await _storage.DeleteAsync(key); // already gone: no error

        Assert.Null(await _storage.OpenReadAsync(key));
    }
}
