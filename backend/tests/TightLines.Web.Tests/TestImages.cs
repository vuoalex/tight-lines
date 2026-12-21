using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace TightLines.Web.Tests;

internal static class TestImages
{
    public static byte[] Png(int width = 8, int height = 4)
    {
        using var image = new Image<Rgba32>(width, height, Color.Green);
        using var output = new MemoryStream();
        image.SaveAsPng(output);
        return output.ToArray();
    }
}
