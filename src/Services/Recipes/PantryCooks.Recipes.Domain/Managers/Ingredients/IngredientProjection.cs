using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Recipes.Domain.Managers.Ingredients;

/// <summary>
/// Catalog's published facts about one canonical ingredient, kept in the <c>recipes</c> schema as a projection of
/// <c>Catalog.IngredientChanged.v1</c> (RP.1.8, PC-141): what the ingredient line parser matches a line's words against,
/// and what a parsed line's ingredient is drawn from.
/// </summary>
/// <remarks>
/// <para>
/// Kept here for the taxonomy's reason (PC-127): parsing on every save against Catalog would put a second service on
/// the editor's write path, and a recipe page would need a second call to name a line's ingredient.
/// </para>
/// <para>
/// Filled by the event and, when the service starts, by Catalog's paged internal read, both by one rule: a row is
/// replaced only by a newer version. Platform reference data: no owner key, nothing anyone's own, and never deleted —
/// Catalog never deletes an ingredient (PC-59), so a line that names one can always be read.
/// </para>
/// </remarks>
public sealed class CatalogIngredient
{
    /// <summary>Catalog's ingredient id, which is the key: what a parsed line stores.</summary>
    public Guid Id { get; set; }

    /// <summary>Its key — <c>red-onion</c> — never changed: what an editor names it by.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>One of <c>IngredientStates</c>, or a state Catalog adds later, which matches nothing.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>The ingredient a merged one answers as, or null.</summary>
    public Guid? MergedIntoId { get; set; }

    /// <summary>Catalog's version when this row was written: an older message is ignored.</summary>
    public int Version { get; set; }

    public ICollection<CatalogIngredientName> Names { get; } = [];

    public ICollection<CatalogIngredientWord> Words { get; } = [];
}

/// <summary>A projected ingredient's name in one locale.</summary>
public sealed class CatalogIngredientName
{
    public Guid IngredientId { get; set; }

    public string Locale { get; set; } = string.Empty;

    public string Singular { get; set; } = string.Empty;

    public string? Plural { get; set; }
}

/// <summary>One word that means a projected ingredient, in its matching form.</summary>
/// <remarks>
/// Not unique by word: one word means one ingredient in Catalog, but two ingredients' messages applied out of order
/// can hold one word under both for a moment (a merge hands words over). The parser treats such a word as meaning
/// neither until the later message lands (PC-141).
/// </remarks>
public sealed class CatalogIngredientWord
{
    public Guid IngredientId { get; set; }

    public string Locale { get; set; } = string.Empty;

    /// <summary>The word in its matching form (<c>BuildingBlocks.Text.MatchingForm</c>).</summary>
    public string Form { get; set; } = string.Empty;

    /// <summary>What the word is to the ingredient: a name, its plural, a synonym or a synonym's plural.</summary>
    public string Kind { get; set; } = string.Empty;
}

/// <summary>The lengths a projected ingredient's columns are bounded by: Catalog's own.</summary>
internal static class IngredientProjectionLengths
{
    public const int Key = 60;

    public const int State = 20;

    public const int Locale = 20;

    /// <summary>A word is at most 80 characters in Catalog, and its matching form is never longer than the word.</summary>
    public const int Word = 80;

    public const int Kind = 20;
}

internal sealed class CatalogIngredientConfiguration : IEntityTypeConfiguration<CatalogIngredient>
{
    public void Configure(EntityTypeBuilder<CatalogIngredient> builder)
    {
        builder.ToTable("Ingredients");
        builder.HasKey(ingredient => ingredient.Id);
        builder.Property(ingredient => ingredient.Id).ValueGeneratedNever();

        builder.Property(ingredient => ingredient.Key).IsRequired().HasMaxLength(IngredientProjectionLengths.Key);
        builder.Property(ingredient => ingredient.State).IsRequired().HasMaxLength(IngredientProjectionLengths.State);
        // The guard reads the version and the write replaces it: two deliveries of one ingredient handled at once
        // would let the older one overwrite the newer. As a concurrency token, the second write finds the row moved
        // on, fails, and its message is delivered again — when the guard sees the newer version and skips it.
        builder.Property(ingredient => ingredient.Version).IsRequired().IsConcurrencyToken();

        // What a person's confirmation names an ingredient by. Unique, as in Catalog, where a key is never reused.
        builder.HasIndex(ingredient => ingredient.Key).IsUnique().HasDatabaseName("UX_Ingredients_Key");

        builder.HasMany(ingredient => ingredient.Names).WithOne()
            .HasForeignKey(name => name.IngredientId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(ingredient => ingredient.Words).WithOne()
            .HasForeignKey(word => word.IngredientId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CatalogIngredientNameConfiguration : IEntityTypeConfiguration<CatalogIngredientName>
{
    public void Configure(EntityTypeBuilder<CatalogIngredientName> builder)
    {
        builder.ToTable("IngredientNames");
        builder.HasKey(name => new { name.IngredientId, name.Locale });
        builder.Property(name => name.Locale).HasMaxLength(IngredientProjectionLengths.Locale);
        builder.Property(name => name.Singular).IsRequired().HasMaxLength(IngredientProjectionLengths.Word);
        builder.Property(name => name.Plural).HasMaxLength(IngredientProjectionLengths.Word);
    }
}

internal sealed class CatalogIngredientWordConfiguration : IEntityTypeConfiguration<CatalogIngredientWord>
{
    public void Configure(EntityTypeBuilder<CatalogIngredientWord> builder)
    {
        builder.ToTable("IngredientWords");
        builder.HasKey(word => new { word.IngredientId, word.Locale, word.Form });
        builder.Property(word => word.Locale).HasMaxLength(IngredientProjectionLengths.Locale);
        builder.Property(word => word.Form).HasMaxLength(IngredientProjectionLengths.Word);
        builder.Property(word => word.Kind).IsRequired().HasMaxLength(IngredientProjectionLengths.Kind);

        // What the parser asks: which ingredients have this word. One seek per save, for every form of every line.
        builder.HasIndex(word => new { word.Locale, word.Form }).HasDatabaseName("IX_IngredientWords_Locale_Form");
    }
}

/// <summary>An ingredient as an event or the backfill describes it, ready for the projection.</summary>
internal sealed record IngredientUpdate(
    Guid Id,
    string Key,
    string State,
    Guid? MergedIntoId,
    int Version,
    IReadOnlyList<IngredientNameUpdate> Names,
    IReadOnlyList<IngredientWordUpdate> Words);

internal sealed record IngredientNameUpdate(string Locale, string Singular, string? Plural);

internal sealed record IngredientWordUpdate(string Locale, string Form, string Kind);

/// <summary>What applying one ingredient did.</summary>
public enum IngredientApplication
{
    /// <summary>Newer than the projection's row, or new: written.</summary>
    Applied,

    /// <summary>The projection already holds this version or a newer one.</summary>
    AlreadyCurrent,

    /// <summary>A producer defect no retry cures: dead-lettered with its reason.</summary>
    Unprojectable,
}

/// <summary>An ingredient a parsed line names, as a page draws it: its key and its name in the default locale.</summary>
/// <param name="Id">The id the line stores.</param>
/// <param name="Key">The key to show — the survivor's, for an ingredient since merged into another.</param>
/// <param name="Name">Its name.</param>
internal sealed record IngredientRef(Guid Id, string Key, string Name);
