using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>
/// The opaque <c>cursor</c> a page of results hands back for the next (<c>.claude/rules/api-contract.md</c>, "Shapes"):
/// where the next page starts in the answer. Opaque so the client never does arithmetic on it, and versioned so a
/// later engine can page another way without reading an old cursor wrongly.
/// </summary>
/// <remarks>
/// An index's answer can shift between two pages as recipes are published; the engine has no stable snapshot to page
/// through, so a reader may see one recipe twice or miss one at a page's edge. Accepted for a search page, and
/// recorded (PC-183).
/// </remarks>
internal static class SearchCursor
{
    private const string Prefix = "o1:";

    public static string Write(int offset) =>
        Base64Url.EncodeToString(Encoding.ASCII.GetBytes(Prefix + offset.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The offset a cursor names, or null when it is not one this service wrote or names no reachable page.</summary>
    public static int? Read(string cursor)
    {
        if (cursor.Length is 0 or > 32)
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = Base64Url.DecodeFromChars(cursor);
        }
        catch (FormatException)
        {
            return null;
        }

        var text = Encoding.ASCII.GetString(bytes);
        if (!text.StartsWith(Prefix, StringComparison.Ordinal)
            || !int.TryParse(text.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var offset)
            || offset <= 0
            || offset >= SearchLimits.MaxReachable)
        {
            return null;
        }

        return offset;
    }
}
