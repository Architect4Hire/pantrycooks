using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Catalog.Domain.Managers.Taxonomy;

/// <summary>The lengths a taxonomy term's columns are bounded by.</summary>
internal static class TaxonomyLimits
{
    /// <summary>A facet's key: one of <c>TaxonomyFacets</c>, the longest of which is <c>main-ingredient</c>.</summary>
    public const int FacetMaxLength = 40;

    /// <summary>A term's key, by the ingredient key's rule: lower-case words and single hyphens.</summary>
    public const int KeyMaxLength = 60;

    /// <summary>A term's name: "Sauce or condiment", never a sentence.</summary>
    public const int NameMaxLength = 80;

    public const int LocaleMaxLength = 20;

    public const int StateMaxLength = 20;

    /// <summary>A hub's one sentence, which is its page's description too: a search result shows about half of this.</summary>
    public const int LedeMaxLength = 300;

    /// <summary>A hub's paragraphs together, blank lines included.</summary>
    public const int BodyMaxLength = 4_000;

    /// <summary>A landing page's "About" section, not an article: Editorial has those.</summary>
    public const int MaxParagraphs = 6;
}

/// <summary>
/// One managed taxonomy term (RP.1.6, RC-06): a cuisine, a course, a meal type, an occasion, a season, a main
/// ingredient, a technique or a piece of equipment a recipe may be described by. Platform reference data, owned here
/// and nowhere else; RP.4.5 (AD-04) lets editors create, rename, merge and retire them.
/// </summary>
/// <remarks>
/// A term's key is unique within its facet and never changes, because a hub's URL is built from it (BR-02). Its
/// <see cref="Version"/> rises with every change and travels in <c>Catalog.TaxonomyTermChanged.v1</c>, so a
/// consumer's projection can tell a newer term from an older one whatever order the events arrive in.
/// </remarks>
internal sealed class TaxonomyTerm
{
    public Guid Id { get; set; }

    public string Facet { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// The term this one was merged into, when it is <c>merged</c> (RP.4.5, PC-391): always one that is not merged
    /// itself, because a merge repoints every earlier duplicate at its own survivor.
    /// </summary>
    public Guid? MergedIntoId { get; set; }

    public ICollection<TaxonomyTermName> Names { get; } = [];

    /// <summary>Its hub's words per locale (PC-390): none for a facet with no hubs, or for a hub nobody has written for.</summary>
    public ICollection<TaxonomyTermLanding> Landings { get; } = [];
}

/// <summary>A term's name in one locale (NF-12).</summary>
internal sealed class TaxonomyTermName
{
    public Guid TermId { get; set; }

    public string Locale { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
}

/// <summary>The landing copy of a term's hub in one locale (BR-02, RP.4.5).</summary>
internal sealed class TaxonomyTermLanding
{
    public Guid TermId { get; set; }

    public string Locale { get; set; } = string.Empty;

    /// <summary>The sentence under the hub's title.</summary>
    public string Lede { get; set; } = string.Empty;

    /// <summary>The paragraphs of its "About" section, a blank line between each: <c>TaxonomyRules.Paragraphs</c> reads them.</summary>
    public string Body { get; set; } = string.Empty;
}

internal sealed class TaxonomyTermConfiguration : IEntityTypeConfiguration<TaxonomyTerm>
{
    public void Configure(EntityTypeBuilder<TaxonomyTerm> builder)
    {
        builder.ToTable("TaxonomyTerms");
        builder.HasKey(term => term.Id);
        builder.Property(term => term.Id).ValueGeneratedNever();

        builder.Property(term => term.Facet).IsRequired().HasMaxLength(TaxonomyLimits.FacetMaxLength);
        builder.Property(term => term.Key).IsRequired().HasMaxLength(TaxonomyLimits.KeyMaxLength);
        builder.Property(term => term.State).IsRequired().HasMaxLength(TaxonomyLimits.StateMaxLength);
        builder.Property(term => term.Version).IsConcurrencyToken();
        builder.Property(term => term.CreatedAt).IsRequired();
        builder.Property(term => term.UpdatedAt).IsRequired();

        // One term per key in a facet: the key is what an editor names it by and what a hub's URL is built from. A
        // key may repeat across facets — "grill" the equipment, "grilling" the technique — because a facet is part
        // of every reference to it.
        builder.HasIndex(term => new { term.Facet, term.Key }).IsUnique().HasDatabaseName("UX_TaxonomyTerms_Facet_Key");

        builder.HasMany(term => term.Names).WithOne()
            .HasForeignKey(name => name.TermId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(term => term.Landings).WithOne()
            .HasForeignKey(landing => landing.TermId)
            .OnDelete(DeleteBehavior.Cascade);

        // A survivor can never be removed from under the terms that stand for it.
        builder.HasOne<TaxonomyTerm>().WithMany()
            .HasForeignKey(term => term.MergedIntoId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TaxonomyTermNameConfiguration : IEntityTypeConfiguration<TaxonomyTermName>
{
    public void Configure(EntityTypeBuilder<TaxonomyTermName> builder)
    {
        builder.ToTable("TaxonomyTermNames");
        builder.HasKey(name => new { name.TermId, name.Locale });
        builder.Property(name => name.Locale).HasMaxLength(TaxonomyLimits.LocaleMaxLength);
        builder.Property(name => name.Name).IsRequired().HasMaxLength(TaxonomyLimits.NameMaxLength);
    }
}

internal sealed class TaxonomyTermLandingConfiguration : IEntityTypeConfiguration<TaxonomyTermLanding>
{
    public void Configure(EntityTypeBuilder<TaxonomyTermLanding> builder)
    {
        builder.ToTable("TaxonomyTermLandings");
        builder.HasKey(landing => new { landing.TermId, landing.Locale });
        builder.Property(landing => landing.Locale).HasMaxLength(TaxonomyLimits.LocaleMaxLength);
        builder.Property(landing => landing.Lede).IsRequired().HasMaxLength(TaxonomyLimits.LedeMaxLength);
        builder.Property(landing => landing.Body).IsRequired().HasMaxLength(TaxonomyLimits.BodyMaxLength);
    }
}
