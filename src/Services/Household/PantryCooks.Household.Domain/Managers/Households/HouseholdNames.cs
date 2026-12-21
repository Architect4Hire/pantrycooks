using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PantryCooks.Household.Domain.Managers.Households;

/// <summary>
/// What a household, and a person in one, may be called. Both names are put in an email to somebody who did not ask for
/// it, so neither may carry a web address, a line break or a character that makes a name read as something else.
/// </summary>
internal static partial class HouseholdNames
{
    /// <summary>Joins an emoji family into one picture, so it is the one format character a name may have.</summary>
    private const char ZeroWidthJoiner = '\u200D';

    /// <summary>Why <paramref name="name"/> is not one, or null when it is.</summary>
    public static string? Problem(string name, int max, string whenEmpty) =>
        name.Length == 0 ? whenEmpty
        : name.Length > max ? $"Use at most {max.ToString(CultureInfo.InvariantCulture)} characters."
        : name.Any(IsUnseen) ? "Use letters, numbers, spaces and punctuation only."
        : WebAddress().IsMatch(name) ? "Leave web addresses out of the name."
        : null;

    /// <summary>Why <paramref name="email"/> is not an address, or null when it is.</summary>
    public static string? EmailProblem(string email) =>
        email.Length > HouseholdLimits.Email ? $"Use at most {HouseholdLimits.Email} characters."
        : !MailAddress.TryCreate(email, out var address) || !string.Equals(address.Address, email, StringComparison.Ordinal)
            ? "Enter an email address like name@example.com."
        : null;

    private static bool IsUnseen(char character) =>
        character != ZeroWidthJoiner
        && (char.IsControl(character)
            || char.GetUnicodeCategory(character) is UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);

    /// <summary>
    /// A scheme, or a dot between a letter and a word: what a mail program turns into a link. The three East Asian full
    /// stops count, because a browser reads each as a dot in an address.
    /// </summary>
    [GeneratedRegex(@"://|[\p{L}\p{N}][.\u3002\uFF0E\uFF61]\p{L}{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex WebAddress();
}

/// <summary>The two random values a household hands out: its address, and an invitation's token.</summary>
internal static class HouseholdSecrets
{
    /// <summary>No vowels, so no address spells a word; no 0, 1, l or i, so one can be read aloud.</summary>
    private const string SlugAlphabet = "bcdfghjkmnpqrstvwxyz23456789";

    private const int TokenBytes = 32;

    public static string NewSlug() => RandomNumberGenerator.GetString(SlugAlphabet, HouseholdLimits.SlugLength);

    /// <summary>256 random bits, URL-safe.</summary>
    public static string NewToken() =>
        System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    /// <summary>
    /// What is stored and looked up. Unsalted and fast on purpose: the token is 256 random bits, so there is nothing to
    /// guess, and a salt would make it impossible to look up.
    /// </summary>
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
