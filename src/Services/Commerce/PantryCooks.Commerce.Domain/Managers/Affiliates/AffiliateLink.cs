using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain.Managers.Affiliates;

/// <summary>Whether a link may be shown. Published vocabulary: the desk's page draws from the word.</summary>
public static class AffiliateLinkStates
{
    /// <summary>Shown wherever it belongs.</summary>
    public const string Active = "active";

    /// <summary>
    /// Kept and shown nowhere: a product withdrawn, a programme left. There is no delete, because an article may hold
    /// the link's id and a link turned on again should come back where it was.
    /// </summary>
    public const string Off = "off";

    public static IReadOnlyList<string> All { get; } = [Active, Off];
}

/// <summary>What a link's columns and reads are bounded by.</summary>
public static class AffiliateLimits
{
    /// <summary>A product's name, as a cook reads it: "Lodge 6-quart Dutch oven".</summary>
    public const int Product = 120;

    /// <summary>The shop, as a cook knows it: "Amazon".</summary>
    public const int Retailer = 60;

    public const int Url = 2048;

    /// <summary>
    /// How many links a recipe page shows. A short list beside a recipe; past this it is a catalogue, and the page
    /// is a recipe's.
    /// </summary>
    public const int MaxOnRecipe = 6;

    /// <summary>How many of each kind one recipe may ask about: a bounded read, whoever asks.</summary>
    public const int MaxAsked = 100;

    /// <summary>How many links one article may ask for, which is how many an article may hold (Editorial's bound).</summary>
    public const int MaxIds = 20;

    public const int DefaultPageSize = 24;

    public const int MaxPageSize = 100;

    /// <summary>How many things the desk's picker offers for what was typed.</summary>
    public const int MaxSubjects = 20;
}

/// <summary>
/// One affiliate link (GR-09, RP.4.6): a product at a shop, and the one piece of equipment or ingredient it is for.
/// </summary>
/// <remarks>
/// <para>
/// <b>There is no column for an account, and none for a placeholder.</b> The address is answered exactly as an editor
/// wrote it, the same for every visitor, so "links carry no account data" is a shape rather than a rule to remember.
/// </para>
/// <para>
/// Nor is there one for a price or a merchant's picture: both go stale, and both have a programme's own terms. A shop's
/// prices arrive with the grocery partners (GR-04), with the store and the time they are true for.
/// </para>
/// </remarks>
internal sealed class AffiliateLink
{
    /// <summary>Version 7, so links are in the order they were made.</summary>
    public Guid Id { get; set; }

    /// <summary>One of <c>AffiliateSubjectKinds</c>.</summary>
    public required string SubjectKind { get; set; }

    /// <summary>
    /// Catalog's id for what it is for, as it was when the link was saved. A merge is followed when the link is read
    /// (<see cref="CatalogSubject.MergedIntoId"/>), never written here.
    /// </summary>
    public Guid SubjectId { get; set; }

    public required string Product { get; set; }

    public required string Retailer { get; set; }

    /// <summary>The https address, as the affiliate programme gave it.</summary>
    public required string Url { get; set; }

    /// <summary>One of <see cref="AffiliateLinkStates"/>.</summary>
    public required string State { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Rises with every change; what the next write must name.</summary>
    public int Version { get; set; }
}

internal sealed class AffiliateLinkConfiguration : IEntityTypeConfiguration<AffiliateLink>
{
    public void Configure(EntityTypeBuilder<AffiliateLink> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AffiliateLinks");
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Id).ValueGeneratedNever();

        builder.Property(link => link.SubjectKind).IsRequired().HasMaxLength(CatalogSubjectLengths.Code);
        builder.Property(link => link.Product).IsRequired().HasMaxLength(AffiliateLimits.Product);
        builder.Property(link => link.Retailer).IsRequired().HasMaxLength(AffiliateLimits.Retailer);
        builder.Property(link => link.Url).IsRequired().HasMaxLength(AffiliateLimits.Url);
        builder.Property(link => link.State).IsRequired().HasMaxLength(CatalogSubjectLengths.Code);

        // The version settles a race in the database: two editors who read one link and both wrote cannot both commit.
        builder.Property(link => link.Version).IsConcurrencyToken();

        // A recipe page's read: the active links for what the recipe uses.
        builder.HasIndex(link => new { link.SubjectId, link.State }).HasDatabaseName("IX_AffiliateLinks_Subject");

        // The desk's page: newest change first.
        builder.HasIndex(link => new { link.UpdatedAt, link.Id }).HasDatabaseName("IX_AffiliateLinks_Updated");
    }
}

/// <summary>What address a link may lead to.</summary>
internal static class AffiliateUrls
{
    /// <summary>
    /// The address as it is kept and shown, or null when a page must not link to it: https only, a real domain name on
    /// its own port, and no sign-in written into it. A public page carries whatever this accepts to every visitor.
    /// </summary>
    public static string? Read(string? given)
    {
        var trimmed = given?.Trim();
        if (string.IsNullOrEmpty(trimmed)
            || trimmed.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0
            || !uri.IsDefaultPort
            || uri.HostNameType != UriHostNameType.Dns
            || !uri.Host.Trim('.').Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        return uri.AbsoluteUri.Length <= AffiliateLimits.Url ? uri.AbsoluteUri : null;
    }
}
