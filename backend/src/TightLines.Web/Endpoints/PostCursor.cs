using System.Buffers.Text;
using System.Globalization;
using System.Text;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Endpoints;

/// <summary>The position of the last post on a page. Clients pass it back unchanged. It grants no access.</summary>
internal readonly record struct PostCursor(DateTimeOffset CreatedAt, int Id)
{
    // Use a post read from PostgreSQL, which keeps microseconds. A finer timestamp could skip or repeat a post.
    public static string After(Post post) => new PostCursor(post.CreatedAt, post.Id).Encode();

    public static bool TryParse(string value, out PostCursor cursor)
    {
        cursor = default;
        if (!Base64Url.IsValid(value))
        {
            return false;
        }

        var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value)).Split(':');
        if (parts.Length != 2 ||
            !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
            ticks > DateTimeOffset.MaxValue.UtcTicks ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id < 1)
        {
            return false;
        }

        cursor = new PostCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        // The decoder accepts padding and whitespace. Accept only the form this API returns.
        return cursor.Encode() == value;
    }

    private string Encode() => Base64Url.EncodeToString(
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{CreatedAt.UtcTicks}:{Id}")));
}
