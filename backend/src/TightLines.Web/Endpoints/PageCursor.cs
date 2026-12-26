using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace TightLines.Web.Endpoints;

/// <summary>
/// The position of the last item on a page. Clients pass it back unchanged. It grants no access.
/// <see cref="Id"/> breaks ties: the post in a post list, or the member in a liker list.
/// </summary>
internal readonly record struct PageCursor(DateTimeOffset CreatedAt, int Id)
{
    // Use a time read from PostgreSQL, which keeps microseconds. A finer timestamp could skip or repeat an item.
    public static string After(DateTimeOffset createdAt, int id) => new PageCursor(createdAt, id).Encode();

    public static IResult Invalid() => Results.ValidationProblem(new Dictionary<string, string[]>
    {
        ["cursor"] = ["The cursor is invalid."],
    });

    public static bool TryParse(string value, out PageCursor cursor)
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

        cursor = new PageCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        // The decoder accepts padding and whitespace. Accept only the form this API returns.
        return cursor.Encode() == value;
    }

    private string Encode() => Base64Url.EncodeToString(
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{CreatedAt.UtcTicks}:{Id}")));
}
