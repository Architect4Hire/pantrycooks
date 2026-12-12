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

    /// <summary>
    /// Whether the row holds Catalog's answers about the ingredient's allergens and diets (RP.1.9). False for a row a
    /// message from before those answers wrote: nothing is known, which is not confirmed — and a later copy of the same
    /// version that carries them is applied, so the answers arrive without waiting for the ingredient's next change.
    /// </summary>
    public bool HasFacts { get; set; }

    /// <summary>
    /// Whether the row holds Catalog's measures — density and measure answer — at all (RP.2.2, PC-236). False for a row
    /// written before them; a later copy of the same version that carries them is applied, as <see cref="HasFacts"/> is.
    /// </summary>
    public bool HasMeasures { get; set; }

    /// <summary>The density's grams, as Catalog's editor entered it ("125 g per 1 cup"), or null when it has none.</summary>
    public decimal? DensityGrams { get; set; }

    /// <summary>The density's amount of <see cref="DensityUnit"/>, or null.</summary>
    public decimal? DensityAmount { get; set; }

    /// <summary>The density's volume unit — Catalog's unit key — or null.</summary>
    public string? DensityUnit { get; set; }

    /// <summary>How a recipe measures it: one of <c>IngredientMeasures</c>, or null for no answer.</summary>
    public string? Measure { get; set; }

    public ICollection<CatalogIngredientName> Names { get; } = [];

    public ICollection<CatalogIngredientWord> Words { get; } = [];

    /// <summary>Catalog's answer about each allergen it has answered; one with no row is not confirmed.</summary>
    public ICollection<CatalogIngredientAllergen> Allergens { get; } = [];

    /// <summary>Catalog's answer about each diet it has answered; one with no row is not confirmed.</summary>
    public ICollection<CatalogIngredientDiet> Diets { get; } = [];
}

/// <summary>A projected ingredient's answer about one allergen: <c>contains</c> or <c>does-not-contain</c>.</summary>
public sealed class CatalogIngredientAllergen
{
    public Guid IngredientId { get; set; }

    public string Allergen { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;
}

/// <summary>A projected ingredient's answer about one diet: <c>suitable</c> or <c>not-suitable</c>.</summary>
public sealed class CatalogIngredientDiet
{
    public Guid IngredientId { get; set; }

    public string Diet { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;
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

    /// <summary>An allergen's or a diet's key: Catalog's vocabulary keys are at most 40 characters.</summary>
    public const int FactKey = 40;

    /// <summary>A measure answer or a density's unit key (RP.2.2).</summary>
    public const int Measure = 20;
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

        builder.Property(ingredient => ingredient.HasFacts).IsRequired();
        builder.Property(ingredient => ingredient.HasMeasures).IsRequired();
        builder.Property(ingredient => ingredient.DensityGrams).HasPrecision(12, 4);
        builder.Property(ingredient => ingredient.DensityAmount).HasPrecision(12, 4);
        builder.Property(ingredient => ingredient.DensityUnit).HasMaxLength(IngredientProjectionLengths.Measure);
        builder.Property(ingredient => ingredient.Measure).HasMaxLength(IngredientProjectionLengths.Measure);

        builder.HasMany(ingredient => ingredient.Allergens).WithOne()
            .HasForeignKey(allergen => allergen.IngredientId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(ingredient => ingredient.Diets).WithOne()
            .HasForeignKey(diet => diet.IngredientId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CatalogIngredientAllergenConfiguration : IEntityTypeConfiguration<CatalogIngredientAllergen>
{
    public void Configure(EntityTypeBuilder<CatalogIngredientAllergen> builder)
    {
        builder.ToTable("IngredientAllergens");
        builder.HasKey(allergen => new { allergen.IngredientId, allergen.Allergen });
        builder.Property(allergen => allergen.Allergen).HasMaxLength(IngredientProjectionLengths.FactKey);
        builder.Property(allergen => allergen.Status).IsRequired().HasMaxLength(IngredientProjectionLengths.State);
    }
}

internal sealed class CatalogIngredientDietConfiguration : IEntityTypeConfiguration<CatalogIngredientDiet>
{
    public void Configure(EntityTypeBuilder<CatalogIngredientDiet> builder)
    {
        builder.ToTable("IngredientDiets");
        builder.HasKey(diet => new { diet.IngredientId, diet.Diet });
        builder.Property(diet => diet.Diet).HasMaxLength(IngredientProjectionLengths.FactKey);
        builder.Property(diet => diet.Status).IsRequired().HasMaxLength(IngredientProjectionLengths.State);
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
/// <remarks>
/// <see cref="Allergens"/> and <see cref="Diets"/> are null when the message did not carry them — one from before
/// RP.1.9 — which says nothing is known, never that there is nothing to know.
/// </remarks>
internal sealed record IngredientUpdate(
    Guid Id,
    string Key,
    string State,
    Guid? MergedIntoId,
    int Version,
    IReadOnlyList<IngredientNameUpdate> Names,
    IReadOnlyList<IngredientWordUpdate> Words,
    IReadOnlyList<(string Allergen, string Status)>? Allergens = null,
    IReadOnlyList<(string Diet, string Status)>? Diets = null,
    IngredientMeasuresUpdate? Measures = null)
{
    /// <summary>Whether the message carried Catalog's answers at all.</summary>
    public bool HasFacts => Allergens is not null && Diets is not null;

    /// <summary>Whether the message carried Catalog's measures at all (RP.2.2).</summary>
    public bool HasMeasures => Measures is not null;
}

/// <summary>
/// An ingredient's density as Catalog's editor entered it, and how a recipe measures it (RP.2.2): any part null when
/// Catalog has none.
/// </summary>
internal sealed record IngredientMeasuresUpdate(decimal? DensityGrams, decimal? DensityAmount, string? DensityUnit, string? Measure);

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
