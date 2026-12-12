using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Domain.Managers.Ingredients;

internal static class IngredientLimits
{
    public const int KeyMaxLength = 60;
    public const int TermMaxLength = 80;
    public const int LocaleMaxLength = 20;
    public const int CitationMaxLength = 400;
    public const int ExternalIdMaxLength = 40;
    public const int VocabularyKeyMaxLength = 40;

    /// <summary>An ingredient's measure answer (RP.2.2): <c>weighed</c>, <c>by-volume</c> or <c>poured</c>.</summary>
    public const int MeasureMaxLength = 20;

    /// <summary>The words a lookup key holds: a term, normalized, is never longer than the term.</summary>
    public const int NormalizedMaxLength = TermMaxLength;
}

internal sealed class IngredientConfiguration : IEntityTypeConfiguration<Ingredient>
{
    public void Configure(EntityTypeBuilder<Ingredient> builder)
    {
        builder.ToTable("Ingredients");
        builder.HasKey(ingredient => ingredient.Id);
        builder.Property(ingredient => ingredient.Id).ValueGeneratedNever();
        builder.Property(ingredient => ingredient.Key).HasMaxLength(IngredientLimits.KeyMaxLength).IsRequired();
        builder.HasIndex(ingredient => ingredient.Key).IsUnique();
        builder.Property(ingredient => ingredient.Status).HasMaxLength(20).IsRequired();
        builder.HasIndex(ingredient => ingredient.Status);
        builder.Property(ingredient => ingredient.AisleKey).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.Property(ingredient => ingredient.Measure).HasMaxLength(IngredientLimits.MeasureMaxLength);
        builder.Property(ingredient => ingredient.Version).IsConcurrencyToken();

        builder.HasOne<ReferenceAisle>().WithMany().HasForeignKey(ingredient => ingredient.AisleKey).OnDelete(DeleteBehavior.Restrict);

        // A merged ingredient points at its survivor, never removed (an ingredient is never hard-deleted).
        builder.HasOne<Ingredient>().WithMany().HasForeignKey(ingredient => ingredient.MergedIntoId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(ingredient => ingredient.Names).WithOne().HasForeignKey(name => name.IngredientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(ingredient => ingredient.Synonyms).WithOne().HasForeignKey(synonym => synonym.IngredientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(ingredient => ingredient.Allergens).WithOne().HasForeignKey(allergen => allergen.IngredientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(ingredient => ingredient.Diets).WithOne().HasForeignKey(diet => diet.IngredientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(ingredient => ingredient.Density).WithOne().HasForeignKey<IngredientDensity>(density => density.IngredientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(ingredient => ingredient.NutritionReferences).WithOne().HasForeignKey(reference => reference.IngredientId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class IngredientNameConfiguration : IEntityTypeConfiguration<IngredientName>
{
    public void Configure(EntityTypeBuilder<IngredientName> builder)
    {
        builder.ToTable("IngredientNames");
        builder.HasKey(name => new { name.IngredientId, name.Locale });
        builder.Property(name => name.Locale).HasMaxLength(IngredientLimits.LocaleMaxLength);
        builder.Property(name => name.Singular).HasMaxLength(IngredientLimits.TermMaxLength).IsRequired();
        builder.Property(name => name.Plural).HasMaxLength(IngredientLimits.TermMaxLength);
    }
}

internal sealed class IngredientSynonymConfiguration : IEntityTypeConfiguration<IngredientSynonym>
{
    public void Configure(EntityTypeBuilder<IngredientSynonym> builder)
    {
        builder.ToTable("IngredientSynonyms");
        builder.HasKey(synonym => synonym.Id);
        builder.Property(synonym => synonym.Id).ValueGeneratedNever();
        builder.Property(synonym => synonym.Locale).HasMaxLength(IngredientLimits.LocaleMaxLength).IsRequired();
        builder.Property(synonym => synonym.Singular).HasMaxLength(IngredientLimits.TermMaxLength).IsRequired();
        builder.Property(synonym => synonym.Plural).HasMaxLength(IngredientLimits.TermMaxLength);
        builder.HasIndex(synonym => new { synonym.IngredientId, synonym.Locale, synonym.Position });
    }
}

internal sealed class IngredientLookupKeyConfiguration : IEntityTypeConfiguration<IngredientLookupKey>
{
    public void Configure(EntityTypeBuilder<IngredientLookupKey> builder)
    {
        builder.ToTable("IngredientLookupKeys");

        // The key is the word: one ingredient per word per locale.
        builder.HasKey(key => new { key.Locale, key.Normalized });
        builder.Property(key => key.Locale).HasMaxLength(IngredientLimits.LocaleMaxLength);
        builder.Property(key => key.Normalized).HasMaxLength(IngredientLimits.NormalizedMaxLength);
        builder.Property(key => key.Kind).HasMaxLength(20).IsRequired();
        builder.Property(key => key.Text).HasMaxLength(IngredientLimits.TermMaxLength).IsRequired();
        builder.HasIndex(key => key.IngredientId);
        builder.HasOne<Ingredient>().WithMany().HasForeignKey(key => key.IngredientId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class IngredientAllergenConfiguration : IEntityTypeConfiguration<IngredientAllergen>
{
    public void Configure(EntityTypeBuilder<IngredientAllergen> builder)
    {
        builder.ToTable("IngredientAllergens");
        builder.HasKey(allergen => new { allergen.IngredientId, allergen.AllergenKey });
        builder.Property(allergen => allergen.AllergenKey).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.Property(allergen => allergen.Status).HasMaxLength(20).IsRequired();
        builder.Property(allergen => allergen.Source).HasMaxLength(20).IsRequired();
        builder.Property(allergen => allergen.Citation).HasMaxLength(IngredientLimits.CitationMaxLength).IsRequired();
        builder.HasOne<ReferenceAllergen>().WithMany().HasForeignKey(allergen => allergen.AllergenKey).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class IngredientDietConfiguration : IEntityTypeConfiguration<IngredientDiet>
{
    public void Configure(EntityTypeBuilder<IngredientDiet> builder)
    {
        builder.ToTable("IngredientDiets");
        builder.HasKey(diet => new { diet.IngredientId, diet.DietKey });
        builder.Property(diet => diet.DietKey).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.Property(diet => diet.Status).HasMaxLength(20).IsRequired();
        builder.Property(diet => diet.Source).HasMaxLength(20).IsRequired();
        builder.Property(diet => diet.Citation).HasMaxLength(IngredientLimits.CitationMaxLength).IsRequired();
        builder.HasOne<ReferenceDiet>().WithMany().HasForeignKey(diet => diet.DietKey).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class IngredientDensityConfiguration : IEntityTypeConfiguration<IngredientDensity>
{
    public void Configure(EntityTypeBuilder<IngredientDensity> builder)
    {
        builder.ToTable("IngredientDensities");
        builder.HasKey(density => density.IngredientId);
        builder.Property(density => density.Grams).HasPrecision(12, 4);
        builder.Property(density => density.Amount).HasPrecision(12, 4);
        builder.Property(density => density.GramsPerMillilitre).HasPrecision(12, 6);
        builder.Property(density => density.UnitKey).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength).IsRequired();
        builder.Property(density => density.Citation).HasMaxLength(IngredientLimits.CitationMaxLength).IsRequired();
        builder.HasOne<MeasurementUnitRow>().WithMany().HasForeignKey(density => density.UnitKey).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class IngredientNutritionReferenceConfiguration : IEntityTypeConfiguration<IngredientNutritionReference>
{
    public void Configure(EntityTypeBuilder<IngredientNutritionReference> builder)
    {
        builder.ToTable("IngredientNutritionReferences");
        builder.HasKey(reference => new { reference.IngredientId, reference.Source });
        builder.Property(reference => reference.Source).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.Property(reference => reference.ExternalId).HasMaxLength(IngredientLimits.ExternalIdMaxLength).IsRequired();
        builder.HasOne<ReferenceNutritionSource>().WithMany().HasForeignKey(reference => reference.Source).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StarterImportConfiguration : IEntityTypeConfiguration<StarterImport>
{
    public void Configure(EntityTypeBuilder<StarterImport> builder)
    {
        builder.ToTable("StarterImports");
        builder.HasKey(import => import.Version);
        builder.Property(import => import.Version).HasMaxLength(40);
    }
}

// The reference tables. One CLR type per table, so each foreign key names its own; seeded from CatalogVocabulary.

internal sealed class ReferenceAisle
{
    public string Key { get; set; } = string.Empty;

    public int Position { get; set; }
}

internal sealed class ReferenceAllergen
{
    public string Key { get; set; } = string.Empty;

    public int Position { get; set; }
}

internal sealed class ReferenceDiet
{
    public string Key { get; set; } = string.Empty;

    public int Position { get; set; }
}

internal sealed class ReferenceNutritionSource
{
    public string Key { get; set; } = string.Empty;

    public int Position { get; set; }
}

internal sealed class ReferenceConfiguration :
    IEntityTypeConfiguration<ReferenceAisle>,
    IEntityTypeConfiguration<ReferenceAllergen>,
    IEntityTypeConfiguration<ReferenceDiet>,
    IEntityTypeConfiguration<ReferenceNutritionSource>,
    IEntityTypeConfiguration<MeasurementUnitRow>
{
    public void Configure(EntityTypeBuilder<ReferenceAisle> builder)
    {
        builder.ToTable("Aisles");
        builder.HasKey(term => term.Key);
        builder.Property(term => term.Key).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.HasData(CatalogVocabulary.Aisles.Select((term, index) => new ReferenceAisle { Key = term.Key, Position = index }));
    }

    public void Configure(EntityTypeBuilder<ReferenceAllergen> builder)
    {
        builder.ToTable("Allergens");
        builder.HasKey(term => term.Key);
        builder.Property(term => term.Key).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.HasData(CatalogVocabulary.Allergens.Select((term, index) => new ReferenceAllergen { Key = term.Key, Position = index }));
    }

    public void Configure(EntityTypeBuilder<ReferenceDiet> builder)
    {
        builder.ToTable("Diets");
        builder.HasKey(term => term.Key);
        builder.Property(term => term.Key).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.HasData(CatalogVocabulary.Diets.Select((term, index) => new ReferenceDiet { Key = term.Key, Position = index }));
    }

    public void Configure(EntityTypeBuilder<ReferenceNutritionSource> builder)
    {
        builder.ToTable("NutritionSources");
        builder.HasKey(term => term.Key);
        builder.Property(term => term.Key).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.HasData(CatalogVocabulary.NutritionSources.Select((term, index) => new ReferenceNutritionSource { Key = term.Key, Position = index }));
    }

    public void Configure(EntityTypeBuilder<MeasurementUnitRow> builder)
    {
        builder.ToTable("MeasurementUnits");
        builder.HasKey(unit => unit.Key);
        builder.Property(unit => unit.Key).HasMaxLength(IngredientLimits.VocabularyKeyMaxLength);
        builder.Property(unit => unit.Dimension).HasMaxLength(20).IsRequired();
        builder.Property(unit => unit.System).HasMaxLength(20).IsRequired();
        builder.Property(unit => unit.BaseAmount).HasPrecision(18, 9);
        builder.HasData(CatalogVocabulary.Units.Select((unit, index) => new MeasurementUnitRow
        {
            Key = unit.Key,
            Dimension = unit.Dimension,
            BaseAmount = unit.BaseAmount,
            System = unit.System,
            Position = index,
        }));
    }
}
