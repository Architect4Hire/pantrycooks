using System.Globalization;
using System.Text;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Commerce.Domain.Managers.Affiliates;

/// <summary>
/// Who may open the affiliate links' desk: any of the four editorial roles, because an article's writer picks a link
/// for it. Only <see cref="Keeper"/> may change one (the owner's decision for RP.4.6, PC-397).
/// </summary>
public static class AffiliateRoles
{
    /// <summary>The one role that adds a link, changes one, and turns one off or on.</summary>
    public const string Keeper = PlatformRoleNames.Editor;

    /// <summary>Everyone who may read them, as one <c>[Authorize(Roles = …)]</c> value.</summary>
    public const string DeskPolicy =
        PlatformRoleNames.Writer + "," + PlatformRoleNames.Editor + "," + PlatformRoleNames.TestKitchen + "," + PlatformRoleNames.Publisher;
}

/// <summary>What adding a link takes.</summary>
/// <param name="SubjectKind">One of <c>AffiliateSubjectKinds</c>.</param>
/// <param name="SubjectId">Catalog's id for what it is for, from the desk's picker.</param>
/// <param name="Product">The product's name. Never a claim that it is safe, or free of an allergen.</param>
/// <param name="Retailer">The shop's name.</param>
/// <param name="Url">The https address, as the affiliate programme gave it.</param>
public sealed record CreateAffiliateLinkViewModel(
    string? SubjectKind, Guid? SubjectId, string? Product, string? Retailer, string? Url);

/// <summary>What saving a link takes: the whole of it, from the version the caller read.</summary>
public sealed record SaveAffiliateLinkViewModel(
    int? Version, string? SubjectKind, Guid? SubjectId, string? Product, string? Retailer, string? Url);

/// <summary>What turning a link off or on takes.</summary>
/// <param name="Version">The version the caller read it at.</param>
public sealed record AffiliateLinkStateViewModel(int? Version);

/// <summary>
/// One link as a public page is told it (GR-09, RP.4.6). The same answer for every visitor: nothing here varies by who
/// is asking, and the address carries nothing about them.
/// </summary>
/// <param name="Id">The link, which is what an article's product block names.</param>
/// <param name="Product">The product's name. Untrusted text.</param>
/// <param name="Retailer">The shop's name, which the page says beside "Affiliate link". Untrusted text.</param>
/// <param name="Url">Where it leads: an https address, as an editor wrote it.</param>
/// <param name="SubjectKind">One of <c>AffiliateSubjectKinds</c>.</param>
/// <param name="Subject">What it is for, in Catalog's words now: "Dutch oven".</param>
public sealed record AffiliateLinkServiceModel(
    Guid Id, string Product, string Retailer, string Url, string SubjectKind, string Subject);

/// <summary>The links a page asked for, in the order it shows them.</summary>
public sealed record AffiliateLinksServiceModel(IReadOnlyList<AffiliateLinkServiceModel> Links);

/// <summary>One link as the desk reads it.</summary>
/// <param name="Id">The link.</param>
/// <param name="Product">The product's name.</param>
/// <param name="Retailer">The shop's name.</param>
/// <param name="Url">Where it leads.</param>
/// <param name="SubjectKind">One of <c>AffiliateSubjectKinds</c>.</param>
/// <param name="SubjectId">What it is for: the survivor's id where Catalog's editors have merged it since.</param>
/// <param name="Subject">Its name, in Catalog's words now.</param>
/// <param name="SubjectOffered">
/// Whether Catalog still offers it. A retired one is on no recipe page, so its link is not either; an article still
/// shows it.
/// </param>
/// <param name="State">One of <see cref="AffiliateLinkStates"/>.</param>
/// <param name="OnRecipes">
/// Whether this is the link recipe pages show for its equipment or ingredient: the newest active one. An article may
/// show any active link.
/// </param>
/// <param name="CreatedAt">When it was added.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="Version">What the next write must name.</param>
/// <param name="Editable">Whether this caller may change it: the server's answer, so no page reasons about roles.</param>
public sealed record AffiliateLinkDeskServiceModel(
    Guid Id,
    string Product,
    string Retailer,
    string Url,
    string SubjectKind,
    Guid SubjectId,
    string Subject,
    bool SubjectOffered,
    string State,
    bool OnRecipes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    bool Editable);

/// <summary>One page of the desk's links, newest change first.</summary>
/// <param name="Links">The page.</param>
/// <param name="NextCursor">Where to read on, or null at the end.</param>
/// <param name="Editable">Whether this caller may add a link.</param>
public sealed record AffiliateDeskPageServiceModel(
    IReadOnlyList<AffiliateLinkDeskServiceModel> Links, string? NextCursor, bool Editable);

/// <summary>One thing a link may be for, as the desk's picker offers it.</summary>
public sealed record AffiliateSubjectServiceModel(Guid Id, string Kind, string Key, string Name);

/// <summary>What the picker offers for what was typed, in name order.</summary>
public sealed record AffiliateSubjectsServiceModel(IReadOnlyList<AffiliateSubjectServiceModel> Subjects);

/// <summary>How the affiliate links' routes refuse (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class AffiliateErrorCodes
{
    /// <summary>A public read asked for something that is not an id, or for more than one page shows.</summary>
    public const string ReadInvalid = "commerce.affiliate-read.invalid";

    /// <summary>The desk's list or picker was asked for something it does not hold.</summary>
    public const string DeskInvalid = "commerce.affiliate-desk.invalid";

    /// <summary>There is no such link.</summary>
    public const string NotFound = "commerce.affiliate-link.not_found";

    /// <summary>The link itself cannot be written as it is.</summary>
    public const string Invalid = "commerce.affiliate-link.invalid";

    /// <summary>Somebody else changed it first. Nothing was written; read it again.</summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "commerce.affiliate-link.stale.conflict";
}

/// <summary>Where the desk's page ended: the last row's change and its id.</summary>
internal static class AffiliateCursor
{
    public static string Write(DateTimeOffset at, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{at.UtcTicks}.{id:N}")))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Where a page starts, or null for a cursor this list never wrote.</summary>
    public static (DateTimeOffset At, Guid Id)? Read(string cursor)
    {
        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');

            return Encoding.UTF8.GetString(Convert.FromBase64String(base64)).Split('.') is [var ticks, var id]
                && long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out var at)
                && at <= DateTimeOffset.MaxValue.UtcTicks
                && Guid.TryParseExact(id, "N", out var link)
                    ? (new DateTimeOffset(at, TimeSpan.Zero), link)
                    : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
