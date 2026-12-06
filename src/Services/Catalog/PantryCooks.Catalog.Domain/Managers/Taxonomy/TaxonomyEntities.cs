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

    public ICollection<TaxonomyTermName> Names { get; } = [];
}

/// <summary>A term's name in one locale (NF-12).</summary>
internal sealed class TaxonomyTermName
{
    public Guid TermId { get; set; }

    public string Locale { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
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
