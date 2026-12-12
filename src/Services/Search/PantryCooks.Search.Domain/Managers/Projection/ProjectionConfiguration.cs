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
    }
}
