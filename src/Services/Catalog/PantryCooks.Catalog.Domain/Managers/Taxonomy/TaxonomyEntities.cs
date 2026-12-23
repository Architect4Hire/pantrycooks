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

    /// <summary>A term's lede: one sentence under the title of the page that browses it, never a paragraph.</summary>
    public const int LedeMaxLength = 300;

    /// <summary>One paragraph of a term's landing copy.</summary>
    public const int ParagraphMaxLength = 1200;

    /// <summary>How many paragraphs one term's landing copy may have: a page, not an article (RP.4.5).</summary>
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

    /// <summary>
    /// The term this one was merged into and that answers for it, null unless <see cref="State"/> is
    /// <c>merged</c> (AD-04, RP.4.5). Catalog cannot see which recipes name a term, so a merge is recorded here and
    /// each consumer rewrites its own references from the event.
    /// </summary>
    public Guid? MergedIntoId { get; set; }

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<TaxonomyTermName> Names { get; } = [];
}

/// <summary>
/// A term's words in one locale (NF-12): the name every page shows it by, and the landing copy of the page that
/// browses it where an editor has written one (AD-04, RP.4.5).
/// </summary>
/// <remarks>
/// The copy sits beside the name rather than in a table of its own because it is the same thing — a term's editorial
/// words in one language — written on the same screen and travelling in the same event. Nothing is ever queried by
/// it, so <see cref="Paragraphs"/> is a JSON array of strings in one column, as Search stores an ingredient's words.
/// </remarks>
internal sealed class TaxonomyTermName
{
    public Guid TermId { get; set; }

    public string Locale { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>One sentence under the title of the page that browses the term, or null where none is written.</summary>
    public string? Lede { get; set; }

    /// <summary>Its landing copy as a JSON array of strings, or null where none is written. Never an empty array.</summary>
    public string? Paragraphs { get; set; }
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

        // No foreign key to the survivor: a merge points at a term in the same table, and a self-referencing cascade
        // is a cycle SQL Server refuses. Business checks the survivor exists before the write (RP.4.5).
        builder.HasIndex(term => term.MergedIntoId).HasDatabaseName("IX_TaxonomyTerms_MergedInto");
        builder.Property(term => term.CreatedAt).IsRequired();
        builder.Property(term => term.UpdatedAt).IsRequired();

        // One term per key in a facet: the key is what an editor names it by and what a hub's URL is built from. A
        // key may repeat across facets — "grill" the equipment, "grilling" the technique — because a facet is part
        // of every reference to it.
        builder.HasIndex(term => new { term.Facet, term.Key }).IsUnique().HasDatabaseName("UX_TaxonomyTerms_Facet_Key");

        builder.HasMany(term => term.Names).WithOne()
            .HasForeignKey(name => name.TermId)
            .OnDelete(DeleteBehavior.Cascade);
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
        builder.Property(name => name.Lede).HasMaxLength(TaxonomyLimits.LedeMaxLength);
    }
}
