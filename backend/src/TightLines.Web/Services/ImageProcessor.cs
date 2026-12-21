using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Memory;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace TightLines.Web.Services;

public enum ImagePurpose
{
    Avatar,
    Catch
}

public sealed class ImageValidationException(string message) : Exception(message);

public static class ImageProcessor
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxRequestBytes = 6 * 1024 * 1024;

    // Restrict format detection itself. Never choose a decoder from the filename or Content-Type.
    private static readonly DecoderOptions _options = new()
    {
        Configuration = new Configuration(
            new JpegConfigurationModule(), new PngConfigurationModule(), new WebpConfigurationModule())
        {
            MemoryAllocator = MemoryAllocator.Create(new MemoryAllocatorOptions { AllocationLimitMegabytes = 128 }),
            MaxDegreeOfParallelism = 2,
        },
        // APNG can include a separate default image before the animation's first two frames.
        MaxFrames = 3,
    };

    public static async Task WriteWebpAsync(
        IFormFile file, ImagePurpose purpose, Stream output, CancellationToken ct)
    {
        if (file.Length is <= 0 or > MaxFileBytes)
        {
            throw new ImageValidationException("Choose a non-empty image up to 5 MiB.");
        }

        var maxSide = purpose switch
        {
            ImagePurpose.Avatar => 256,
            ImagePurpose.Catch => 2048,
            _ => throw new ArgumentOutOfRangeException(nameof(purpose)),
        };

        ct.ThrowIfCancellationRequested();
        await using var input = file.OpenReadStream();
        using var image = await DecodeAsync(input, ct);
        ct.ThrowIfCancellationRequested();
        image.Mutate(x => x.AutoOrient());
        if (image.Width > maxSide || image.Height > maxSide)
        {
            image.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new Size(maxSide, maxSide),
                Mode = ResizeMode.Max,
            }));
        }

        ct.ThrowIfCancellationRequested();
        await image.SaveAsWebpAsync(output, new WebpEncoder { Quality = 85, SkipMetadata = true }, ct);
    }

    private static async Task<Image<Rgba32>> DecodeAsync(Stream input, CancellationToken ct)
    {
        try
        {
            var info = await Image.IdentifyAsync(_options, input, ct);
            if (info.Width > 10_000 || info.Height > 10_000 || (long)info.Width * info.Height > 24_000_000)
            {
                throw new ImageValidationException("Use an image up to 24 megapixels and 10,000 pixels per side.");
            }

            if (info.FrameMetadataCollection.Count > 1)
            {
                throw new ImageValidationException("Animated images are not supported.");
            }

            input.Position = 0;
            var image = await Image.LoadAsync<Rgba32>(_options, input, ct);
            if (image.Frames.Count != 1)
            {
                image.Dispose();
                throw new ImageValidationException("Animated images are not supported.");
            }

            return image;
        }
        catch (Exception ex) when (ex is ImageFormatException or NotSupportedException or InvalidMemoryOperationException)
        {
            throw new ImageValidationException("Choose a valid JPEG, PNG or WebP image.");
        }
    }
}
