using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Search.Domain.Managers.Projection;

namespace PantryCooks.Search.Domain;

/// <summary>
/// The Search service's context, in the <c>search</c> schema (RP.1.13): its copy of every published recipe, its copies
/// of Catalog's ingredients and taxonomy terms, and the outbox, inbox and idempotency tables every service has. The
/// index itself is the engine's; this is what it is built from.
/// </summary>
/// <remarks>
/// Published content and platform reference data: nothing here has an owner key or a query filter, and every table is
/// listed in <see cref="Managers.DataRights.SearchAccountData.Tables"/> as holding no account data (RP.0.8).
/// </remarks>
public sealed class SearchDbContext(DbContextOptions<SearchDbContext> options) : ServiceDbContext(options)
{
    public const string SchemaName = "search";

    public override string Schema => SchemaName;

    internal DbSet<RecipeDocument> RecipeDocuments => Set<RecipeDocument>();

    internal DbSet<RecipeDocumentTerm> RecipeDocumentTerms => Set<RecipeDocumentTerm>();

    /// <summary>The recipes that have left the public, so a late publication cannot put one back (RP.3.2).</summary>
    internal DbSet<RemovedRecipe> RemovedRecipes => Set<RemovedRecipe>();

    /// <summary>Each recipe's rating figures, as Community says them (CM-03, RP.3.7).</summary>
    internal DbSet<RecipeRating> RecipeRatings => Set<RecipeRating>();

    internal DbSet<SearchIngredient> Ingredients => Set<SearchIngredient>();

    internal DbSet<SearchIngredientWord> IngredientWords => Set<SearchIngredientWord>();

    internal DbSet<SearchTerm> TaxonomyTerms => Set<SearchTerm>();

    internal DbSet<BackfillProgress> BackfillProgress => Set<BackfillProgress>();

    internal DbSet<RecipeViewCount> RecipeViewCounts => Set<RecipeViewCount>();

    internal DbSet<ViewRankingState> ViewRankingStates => Set<ViewRankingState>();

    internal DbSet<TrendingRecipe> TrendingRecipes => Set<TrendingRecipe>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new RecipeDocumentConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeDocumentTermConfiguration());
        modelBuilder.ApplyConfiguration(new RemovedRecipeConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeRatingConfiguration());
        modelBuilder.ApplyConfiguration(new SearchIngredientConfiguration());
        modelBuilder.ApplyConfiguration(new SearchIngredientWordConfiguration());
        modelBuilder.ApplyConfiguration(new SearchTermConfiguration());
        modelBuilder.ApplyConfiguration(new BackfillProgressConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeViewCountConfiguration());
        modelBuilder.ApplyConfiguration(new ViewRankingStateConfiguration());
        modelBuilder.ApplyConfiguration(new TrendingRecipeConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class SearchDesignTimeFactory : ServiceDesignTimeDbContextFactory<SearchDbContext>;
