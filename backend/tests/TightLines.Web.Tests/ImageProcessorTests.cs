using Microsoft.AspNetCore.Http;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.Metadata.Profiles.Iptc;
using SixLabors.ImageSharp.Metadata.Profiles.Xmp;
using SixLabors.ImageSharp.PixelFormats;
using TightLines.Web.Services;

namespace TightLines.Web.Tests;

public class ImageProcessorTests
{
    private static async Task<byte[]> Process(byte[] bytes, ImagePurpose purpose = ImagePurpose.Avatar,
        CancellationToken ct = default)
    {
        using var input = new MemoryStream(bytes);
        using var output = new MemoryStream();
        var file = new FormFile(input, 0, bytes.Length, "image", "misleading.gif");
        await ImageProcessor.WriteWebpAsync(file, purpose, output, ct);
        return output.ToArray();
    }

    [Theory]
    [InlineData(ImagePurpose.Avatar, 512, 128, 256, 64)]
    [InlineData(ImagePurpose.Catch, 512, 128, 512, 128)]
    [InlineData(ImagePurpose.Catch, 300, 2400, 256, 2048)]
    [InlineData(ImagePurpose.Avatar, 24, 48, 24, 48)]
    public async Task Png_FitsInsideBoundsWithoutUpscaling(
        ImagePurpose purpose, int width, int height, int expectedWidth, int expectedHeight)
    {
        var bytes = await Process(TestImages.Png(width, height), purpose);
        using var result = Image.Load(bytes);
        Assert.Equal(WebpFormat.Instance, result.Metadata.DecodedImageFormat);
        Assert.Equal(new Size(expectedWidth, expectedHeight), result.Size);
        Assert.Single(result.Frames);
    }

    [Fact]
    public async Task Jpeg_AppliesOrientationBeforeRemovingLocationAndMetadata()
    {
        using var original = new Image<Rgba32>(80, 40, Color.Blue);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, (ushort)6);
        exif.SetValue(ExifTag.GPSLatitudeRef, "N");
        exif.SetValue(ExifTag.GPSLatitude, [new Rational(59), new Rational(20), new Rational(0)]);
        original.Metadata.ExifProfile = exif;
        original.Metadata.XmpProfile = new XmpProfile("<location>hidden</location>"u8.ToArray());
        var iptc = new IptcProfile();
        iptc.SetValue(IptcTag.City, "hidden");
        original.Metadata.IptcProfile = iptc;
        using var encoded = new MemoryStream();
        original.SaveAsJpeg(encoded);
        var bytes = encoded.ToArray();
        var input = Image.Identify(bytes);
        Assert.True(input.Metadata.ExifProfile!.TryGetValue(ExifTag.GPSLatitude, out _));
        Assert.NotNull(input.Metadata.XmpProfile);
        Assert.NotNull(input.Metadata.IptcProfile);

        using var result = Image.Load(await Process(bytes));
        Assert.Equal(new Size(40, 80), result.Size);
        Assert.Null(result.Metadata.ExifProfile);
        Assert.Null(result.Metadata.XmpProfile);
        Assert.Null(result.Metadata.IptcProfile);
    }

    [Fact]
    public async Task Webp_AllowsStaticButRejectsAnimation()
    {
        using var original = new Image<Rgba32>(20, 10, Color.Red);
        using var single = new MemoryStream();
        original.SaveAsWebp(single);
        using var processed = Image.Load(await Process(single.ToArray()));
        Assert.Equal(original.Size, processed.Size);

        using var second = new Image<Rgba32>(20, 10, Color.Blue);
        original.Frames.AddFrame(second.Frames.RootFrame);
        using var animated = new MemoryStream();
        original.SaveAsWebp(animated);
        await Assert.ThrowsAsync<ImageValidationException>(() => Process(animated.ToArray()));
    }

    [Fact]
    public async Task RejectsAnimatedPng()
    {
        using var original = new Image<Rgba32>(8, 8, Color.Red);
        using var second = new Image<Rgba32>(8, 8, Color.Blue);
        original.Frames.AddFrame(second.Frames.RootFrame);
        using var animated = new MemoryStream();
        original.SaveAsPng(animated);
        using var decoded = Image.Load(animated.ToArray());
        Assert.Equal(2, decoded.Frames.Count);
        await Assert.ThrowsAsync<ImageValidationException>(() => Process(animated.ToArray()));
    }

    [Fact]
    public async Task RejectsUnsupportedEmptyAndCorruptContent()
    {
        using var original = new Image<Rgba32>(10, 10);
        using var gif = new MemoryStream();
        original.SaveAsGif(gif);
        await Assert.ThrowsAsync<ImageValidationException>(() => Process(gif.ToArray()));
        await Assert.ThrowsAsync<ImageValidationException>(() => Process([]));
        await Assert.ThrowsAsync<ImageValidationException>(() => Process(TestImages.Png()[..16]));
        await Assert.ThrowsAsync<ImageValidationException>(() => Process([0xff, 0xd8, 0xff, 0xe0, 0, 0]));
    }

    [Fact]
    public async Task RejectsExcessFileSizeOrDimensions()
    {
        await Assert.ThrowsAsync<ImageValidationException>(() => Process(new byte[ImageProcessor.MaxFileBytes + 1]));
        await Assert.ThrowsAsync<ImageValidationException>(() => Process(TestImages.Png(10_001, 1)));
        await Assert.ThrowsAsync<ImageValidationException>(() => Process(TestImages.Png(1, 10_001)));

        // A single-channel PNG keeps this high pixel count fixture small.
        using var large = new Image<L8>(6000, 4001);
        using var encoded = new MemoryStream();
        large.SaveAsPng(encoded);
        var error = await Assert.ThrowsAsync<ImageValidationException>(() => Process(encoded.ToArray()));
        Assert.Contains("24 megapixels", error.Message);
    }

    [Fact]
    public async Task CanceledRequest_StopsProcessing()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Process(TestImages.Png(), ct: new CancellationToken(canceled: true)));
    }
}
