using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain;

/// <summary>
/// The Catalog service's context, in the <c>catalog</c> schema (RP.0.9): canonical ingredients with their names,
/// synonyms, lookup words, allergen flags, densities and nutrition links; the reference terms they point at (aisles,
/// allergens, diets, measurement units, nutrition sources); the managed taxonomy terms recipes are described by
/// (RP.1.6); the starter imports; and the outbox, inbox and idempotency tables every service has.
/// </summary>
/// <remarks>
/// Platform reference data: nothing here has an owner key or a query filter, and every table is listed in
/// <see cref="Managers.DataRights.CatalogAccountData.Tables"/> as holding no account data (RP.0.8).
/// </remarks>
public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : ServiceDbContext(options)
{
    public const string SchemaName = "catalog";

    public override string Schema => SchemaName;

    internal DbSet<Ingredient> Ingredients => Set<Ingredient>();

    internal DbSet<IngredientName> IngredientNames => Set<IngredientName>();

    internal DbSet<IngredientSynonym> IngredientSynonyms => Set<IngredientSynonym>();

    internal DbSet<IngredientLookupKey> IngredientLookupKeys => Set<IngredientLookupKey>();

    internal DbSet<IngredientAllergen> IngredientAllergens => Set<IngredientAllergen>();

    internal DbSet<IngredientDiet> IngredientDiets => Set<IngredientDiet>();

    internal DbSet<IngredientDensity> IngredientDensities => Set<IngredientDensity>();

    internal DbSet<IngredientNutritionReference> IngredientNutritionReferences => Set<IngredientNutritionReference>();

    internal DbSet<StarterImport> StarterImports => Set<StarterImport>();

    /// <summary>The managed taxonomy terms a recipe may be described by (RC-06), with their names per locale.</summary>
    internal DbSet<TaxonomyTerm> TaxonomyTerms => Set<TaxonomyTerm>();

    internal DbSet<TaxonomyTermName> TaxonomyTermNames => Set<TaxonomyTermName>();

    /// <summary>The landing copy of the hubs those terms have (RP.4.5).</summary>
    internal DbSet<TaxonomyTermLanding> TaxonomyTermLandings => Set<TaxonomyTermLanding>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var reference = new ReferenceConfiguration();
        modelBuilder.ApplyConfiguration<ReferenceAisle>(reference);
        modelBuilder.ApplyConfiguration<ReferenceAllergen>(reference);
        modelBuilder.ApplyConfiguration<ReferenceDiet>(reference);
        modelBuilder.ApplyConfiguration<ReferenceNutritionSource>(reference);
        modelBuilder.ApplyConfiguration<MeasurementUnitRow>(reference);

        modelBuilder.ApplyConfiguration(new IngredientConfiguration());
        modelBuilder.ApplyConfiguration(new IngredientNameConfiguration());
        modelBuilder.ApplyConfiguration(new IngredientSynonymConfiguration());
        modelBuilder.ApplyConfiguration(new IngredientLookupKeyConfiguration());
        modelBuilder.ApplyConfiguration(new IngredientAllergenConfiguration());
        modelBuilder.ApplyConfiguration(new IngredientDietConfiguration());
        modelBuilder.ApplyConfiguration(new IngredientDensityConfiguration());
        modelBuilder.ApplyConfiguration(new IngredientNutritionReferenceConfiguration());
        modelBuilder.ApplyConfiguration(new StarterImportConfiguration());
        modelBuilder.ApplyConfiguration(new TaxonomyTermConfiguration());
        modelBuilder.ApplyConfiguration(new TaxonomyTermNameConfiguration());
        modelBuilder.ApplyConfiguration(new TaxonomyTermLandingConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class CatalogDesignTimeFactory : ServiceDesignTimeDbContextFactory<CatalogDbContext>;
