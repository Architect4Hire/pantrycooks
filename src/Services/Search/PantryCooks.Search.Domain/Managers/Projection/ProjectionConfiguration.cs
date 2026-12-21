using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Search.Domain.Managers.Projection;

/// <summary>The lengths Search's copies are bounded by: Recipes' and Catalog's own, so nothing they send is cut.</summary>
public static class ProjectionLengths
{
    public const int Slug = 120;

    public const int Title = 200;

    public const int Summary = 500;

    /// <summary>A source, a state, a facet, a difficulty: a value from a published list.</summary>
    public const int Code = 40;

    /// <summary>An ingredient's or a term's key.</summary>
    public const int Key = 100;

    public const int TermName = 100;

    /// <summary>A hub's one sentence (RP.4.5), with room beyond Catalog's own bound of 300.</summary>
    public const int LandingLede = 500;

    /// <summary>
    /// An ingredient word in its own row (RP.1.15). Longer than anything a search can name
    /// (<c>IngredientTokens.MaxLength</c>), so every word a search could type is held; a longer one is left out of the rows
    /// and still means its ingredient through the words column.
    /// </summary>
    public const int Word = 200;
}

internal sealed class RecipeDocumentConfiguration : IEntityTypeConfiguration<RecipeDocument>
{
    public void Configure(EntityTypeBuilder<RecipeDocument> builder)
    {
        builder.ToTable("RecipeDocuments");
        builder.HasKey(document => document.RecipeId);
        builder.Property(document => document.RecipeId).ValueGeneratedNever();
        builder.Property(document => document.Slug).IsRequired().HasMaxLength(ProjectionLengths.Slug);
        builder.Property(document => document.Title).IsRequired().HasMaxLength(ProjectionLengths.Title);
        builder.Property(document => document.Summary).HasMaxLength(ProjectionLengths.Summary);
        builder.Property(document => document.Source).IsRequired().HasMaxLength(ProjectionLengths.Code);
        builder.Property(document => document.Difficulty).HasMaxLength(ProjectionLengths.Code);
        builder.Property(document => document.IngredientLines).IsRequired();
        builder.Property(document => document.DietTags).IsRequired();
        builder.Property(document => document.AllergenTags).IsRequired();

        builder.HasMany(document => document.Terms).WithOne()
            .HasForeignKey(term => term.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RecipeDocumentTermConfiguration : IEntityTypeConfiguration<RecipeDocumentTerm>
{
    public void Configure(EntityTypeBuilder<RecipeDocumentTerm> builder)
    {
        builder.ToTable("RecipeDocumentTerms");
        builder.HasKey(term => new { term.RecipeId, term.TermId });

        // A term's rename finds the recipes to index again by this.
        builder.HasIndex(term => term.TermId).HasDatabaseName("IX_RecipeDocumentTerms_Term");
    }
}

internal sealed class BackfillProgressConfiguration : IEntityTypeConfiguration<BackfillProgress>
{
    public void Configure(EntityTypeBuilder<BackfillProgress> builder)
    {
        builder.ToTable("BackfillProgress");
        builder.HasKey(progress => progress.Name);
        builder.Property(progress => progress.Name).HasMaxLength(ProjectionLengths.Code);
    }
}

internal sealed class SearchIngredientConfiguration : IEntityTypeConfiguration<SearchIngredient>
{
    public void Configure(EntityTypeBuilder<SearchIngredient> builder)
    {
        builder.ToTable("Ingredients");
        builder.HasKey(ingredient => ingredient.IngredientId);
        builder.Property(ingredient => ingredient.IngredientId).ValueGeneratedNever();
        builder.Property(ingredient => ingredient.Key).IsRequired().HasMaxLength(ProjectionLengths.Key);
        builder.Property(ingredient => ingredient.State).IsRequired().HasMaxLength(ProjectionLengths.Code);
        builder.Property(ingredient => ingredient.Words).IsRequired();

        // Which ingredients were merged into one a search names: a lookup by the survivor.
        builder.HasIndex(ingredient => ingredient.MergedIntoId);
    }
}

internal sealed class SearchIngredientWordConfiguration : IEntityTypeConfiguration<SearchIngredientWord>
{
    public void Configure(EntityTypeBuilder<SearchIngredientWord> builder)
    {
        builder.ToTable("IngredientWords");

        // A word under two ingredients is two rows: a copy applying two messages out of order can hold one so for a
        // moment, and a search that finds two reads the word as itself rather than either ingredient (PC-180's rule).
        builder.HasKey(word => new { word.Word, word.IngredientId });
        builder.Property(word => word.Word).HasMaxLength(ProjectionLengths.Word);
        builder.HasIndex(word => word.IngredientId);
        builder.HasOne<SearchIngredient>().WithMany()
            .HasForeignKey(word => word.IngredientId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SearchTermConfiguration : IEntityTypeConfiguration<SearchTerm>
{
    public void Configure(EntityTypeBuilder<SearchTerm> builder)
    {
        builder.ToTable("TaxonomyTerms");
        builder.HasKey(term => term.TermId);
        builder.Property(term => term.TermId).ValueGeneratedNever();
        builder.Property(term => term.Facet).IsRequired().HasMaxLength(ProjectionLengths.Code);
        builder.Property(term => term.Key).IsRequired().HasMaxLength(ProjectionLengths.Key);
        builder.Property(term => term.State).IsRequired().HasMaxLength(ProjectionLengths.Code);
        builder.Property(term => term.Name).HasMaxLength(ProjectionLengths.TermName);
        builder.Property(term => term.LandingLede).HasMaxLength(ProjectionLengths.LandingLede);

        // What a hub's address names (RP.4.5), read on every hub. Not unique: Catalog's own index is, and a copy that
        // refused a message over it would be a hub that stopped updating.
        builder.HasIndex(term => new { term.Facet, term.Key }).HasDatabaseName("IX_TaxonomyTerms_Facet_Key");
    }
}

internal sealed class RecipeViewCountConfiguration : IEntityTypeConfiguration<RecipeViewCount>
{
    public void Configure(EntityTypeBuilder<RecipeViewCount> builder)
    {
        builder.ToTable("RecipeViewCounts");
        builder.HasKey(count => count.RecipeId);
        builder.Property(count => count.RecipeId).ValueGeneratedNever();

        // The trending pass reads the leaderboard in this order, and nothing reads it in another.
        builder.HasIndex(count => count.Views).HasDatabaseName("IX_RecipeViewCounts_Views");

        // A recipe that leaves Search's copy takes its count with it: the leaderboard can never name a recipe the
        // copy no longer holds, which is what the trending row is drawn from.
        builder.HasOne<RecipeDocument>().WithMany()
            .HasForeignKey(count => count.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ViewRankingStateConfiguration : IEntityTypeConfiguration<ViewRankingState>
{
    public void Configure(EntityTypeBuilder<ViewRankingState> builder)
    {
        builder.ToTable("ViewRankingState");
        builder.HasKey(state => state.Name);
        builder.Property(state => state.Name).HasMaxLength(ProjectionLengths.Code);
    }
}

internal sealed class TrendingRecipeConfiguration : IEntityTypeConfiguration<TrendingRecipe>
{
    public void Configure(EntityTypeBuilder<TrendingRecipe> builder)
    {
        builder.ToTable("TrendingRecipes");
        builder.HasKey(trending => trending.RecipeId);
        builder.Property(trending => trending.RecipeId).ValueGeneratedNever();

        // The home page's read: the row in its own order, a handful of rows at a time.
        builder.HasIndex(trending => trending.Rank).HasDatabaseName("IX_TrendingRecipes_Rank");

        // As above: a recipe Search's copy has dropped is never in the row a home page draws.
        builder.HasOne<RecipeDocument>().WithMany()
            .HasForeignKey(trending => trending.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RemovedRecipeConfiguration : IEntityTypeConfiguration<RemovedRecipe>
{
    public void Configure(EntityTypeBuilder<RemovedRecipe> builder)
    {
        builder.ToTable("RemovedRecipes");
        builder.HasKey(removed => removed.RecipeId);
        builder.Property(removed => removed.RecipeId).ValueGeneratedNever();
        builder.Property(removed => removed.State).IsRequired().HasMaxLength(ProjectionLengths.Code);
    }
}

internal sealed class RecipeRatingConfiguration : IEntityTypeConfiguration<RecipeRating>
{
    public void Configure(EntityTypeBuilder<RecipeRating> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeRatings");
        builder.HasKey(rating => rating.RecipeId);
        builder.Property(rating => rating.RecipeId).ValueGeneratedNever();

        // Two decimals, as Community rounds it: a figure a consumer re-rounds is a second answer to one question.
        builder.Property(rating => rating.Average).HasPrecision(4, 2);
    }
}
