using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.Taxonomy;

/// <summary>
/// Catalog's published facts about one managed taxonomy term, kept in the <c>recipes</c> schema as a projection of
/// <c>Catalog.TaxonomyTermChanged.v1</c> (RP.1.6, <c>.claude/rules/services.md</c>, "Communication").
/// </summary>
/// <remarks>
/// <para>
/// Catalog owns the taxonomy (RC-06, and RP.4.5's editors change it there); Recipes keeps this copy for two reasons.
/// A recipe may be given only a term on the managed list, and checking that against Catalog on every save would put
/// a second service on the editor's write path; and a recipe page's terms are drawn from the recipe's own answer,
/// with no second call on the render path (<c>.claude/rules/seo-ssr.md</c>).
/// </para>
/// <para>
/// Filled two ways by one rule. Each event is applied when its <see cref="Version"/> is newer than the row's, and
/// when the service starts it reads every term from Catalog's internal API and applies those by the same rule
/// (PC-60's backfill, PC-130), so a message the broker lost is made good on the next start.
/// </para>
/// <para>
/// Platform reference data: no owner key, nothing anyone's own, and never deleted — a term in use is retired, never
/// removed (AD-04), so a recipe's reference to one can always be read. A merged one stays too, naming its survivor.
/// </para>
/// </remarks>
public sealed class TaxonomyTerm
{
    /// <summary>Catalog's term id, which is the key: a recipe stores this.</summary>
    public Guid Id { get; set; }

    /// <summary>One of <c>TaxonomyFacets</c>, as Catalog named it.</summary>
    public string Facet { get; set; } = string.Empty;

    /// <summary>Its key within its facet: what an editor names it by.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// One of <c>TaxonomyTermStates</c>, or a state Catalog adds later. Only <c>active</c> is offered, so a state this
    /// service has not been taught is treated as one it may not add.
    /// </summary>
    public string State { get; set; } = string.Empty;

    /// <summary>Catalog's version of the term when this row was written: an older event is ignored.</summary>
    public int Version { get; set; }

    /// <summary>
    /// The term this one stands for since its editors merged it (AD-04, RP.4.5), and null otherwise. A recipe that
    /// names a merged term is rewritten to name the survivor (<c>TaxonomyMergeSweep</c>). No foreign key: the two
    /// terms' events arrive in any order, so the survivor may not be here yet.
    /// </summary>
    public Guid? MergedIntoId { get; set; }

    public ICollection<TaxonomyTermName> Names { get; } = [];
}

/// <summary>A projected term's words in one locale.</summary>
public sealed class TaxonomyTermName
{
    public Guid TermId { get; set; }

    public string Locale { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// One term on one recipe (RC-06), in the place its editor put it within its facet: the first cuisine named is the
/// one the recipe is most.
/// </summary>
public sealed class RecipeTaxonomyTerm
{
    public Guid RecipeId { get; set; }

    /// <summary>Catalog's term id, from the projection.</summary>
    public Guid TermId { get; set; }

    /// <summary>Its place among the recipe's terms of the same facet, from 1.</summary>
    public int Position { get; set; }
}

/// <summary>The lengths a projected term's columns are bounded by: Catalog's own.</summary>
internal static class TaxonomyLengths
{
    public const int Facet = 40;

    public const int Key = 60;

    public const int State = 20;

    public const int Locale = 20;

    public const int Name = 80;
}

internal sealed class TaxonomyTermConfiguration : IEntityTypeConfiguration<TaxonomyTerm>
{
    public void Configure(EntityTypeBuilder<TaxonomyTerm> builder)
    {
        builder.ToTable("TaxonomyTerms");

        // Catalog's id is the key: the projection holds one row per term, whatever order the events arrive in.
        builder.HasKey(term => term.Id);
        builder.Property(term => term.Id).ValueGeneratedNever();

        builder.Property(term => term.Facet).IsRequired().HasMaxLength(TaxonomyLengths.Facet);
        builder.Property(term => term.Key).IsRequired().HasMaxLength(TaxonomyLengths.Key);
        builder.Property(term => term.State).IsRequired().HasMaxLength(TaxonomyLengths.State);
        // As the ingredient projection's (RP.1.8): two deliveries of one term at once cannot let the older one win.
        builder.Property(term => term.Version).IsRequired().IsConcurrencyToken();

        // What an editor's save is checked against: a facet and a key name one term, as they do in Catalog, whose
        // own unique index this mirrors. A key is never changed or reused there, so two ids never share one here.
        builder.HasIndex(term => new { term.Facet, term.Key }).IsUnique().HasDatabaseName("UX_TaxonomyTerms_Facet_Key");

        // The merged terms alone, which is what the merge sweep starts from: a handful among hundreds, and most
        // often none.
        builder.HasIndex(term => term.MergedIntoId).HasDatabaseName("IX_TaxonomyTerms_MergedInto")
            .HasFilter("[MergedIntoId] IS NOT NULL");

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
        builder.Property(name => name.Locale).HasMaxLength(TaxonomyLengths.Locale);
        builder.Property(name => name.Name).IsRequired().HasMaxLength(TaxonomyLengths.Name);
    }
}

internal sealed class RecipeTaxonomyTermConfiguration : IEntityTypeConfiguration<RecipeTaxonomyTerm>
{
    public void Configure(EntityTypeBuilder<RecipeTaxonomyTerm> builder)
    {
        builder.ToTable("RecipeTaxonomyTerms");

        // A recipe has a term once: the same cuisine twice is a mistake, not a choice.
        builder.HasKey(link => new { link.RecipeId, link.TermId });
        builder.Property(link => link.Position).IsRequired();

        builder.HasOne<Recipe>().WithMany()
            .HasForeignKey(link => link.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict: a projected term is never deleted, and if one ever were, a recipe that names it must stop that
        // rather than silently lose a term.
        builder.HasOne<TaxonomyTerm>().WithMany()
            .HasForeignKey(link => link.TermId)
            .OnDelete(DeleteBehavior.Restrict);

        // Every recipe with one term: what a hub's grid (BR-02) and a merge's rewrite (AD-04) read by.
        builder.HasIndex(link => link.TermId).HasDatabaseName("IX_RecipeTaxonomyTerms_Term");
    }
}
