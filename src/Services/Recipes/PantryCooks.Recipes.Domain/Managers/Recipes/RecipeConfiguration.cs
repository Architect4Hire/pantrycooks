using PantryCooks.Recipes.Domain.Managers.Parsing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>The lengths every recipe column is bounded by, so no row is unbounded.</summary>
public static class RecipeLengths
{
    /// <summary>A slug: long enough for a real title, short enough for a clean URL.</summary>
    public const int Slug = 120;

    public const int Title = 200;

    public const int Summary = 500;

    /// <summary>A group heading: "For the sauce", not a paragraph.</summary>
    public const int GroupName = 100;

    /// <summary>One ingredient line as its author typed it: "2 tbsp olive oil, plus more for the tin".</summary>
    public const int IngredientLineText = 500;

    /// <summary>One step of a method. Long enough for a paragraph, short enough that it is still one step.</summary>
    public const int StepText = 2000;

    /// <summary>A status, a source, a reason: a value from a published list.</summary>
    public const int Code = 40;

    public const int Credit = 200;

    public const int AltText = 500;

    /// <summary>
    /// What the test kitchen found, as Editorial holds it (ED-01, RP.4.2). The same bound Editorial's own column
    /// has, so a note that fits there fits here.
    /// </summary>
    public const int TesterNotes = 2000;
}

internal sealed class RecipeConfiguration : IEntityTypeConfiguration<Recipe>
{
    public void Configure(EntityTypeBuilder<Recipe> builder)
    {
        builder.ToTable("Recipes");
        builder.HasKey(recipe => recipe.Id);
        builder.Property(recipe => recipe.Id).ValueGeneratedNever();

        builder.Property(recipe => recipe.Slug).IsRequired().HasMaxLength(RecipeLengths.Slug);
        builder.Property(recipe => recipe.Title).IsRequired().HasMaxLength(RecipeLengths.Title);
        builder.Property(recipe => recipe.Summary).HasMaxLength(RecipeLengths.Summary);
        builder.Property(recipe => recipe.Status).IsRequired().HasMaxLength(RecipeLengths.Code);
        builder.Property(recipe => recipe.YieldText).HasMaxLength(RecipeFactLimits.YieldText);
        builder.Property(recipe => recipe.YieldBatchKind).HasMaxLength(RecipeParseLengths.QuantityKind);
        builder.Property(recipe => recipe.YieldBatchUnitKey).HasMaxLength(RecipeParseLengths.UnitKey);
        builder.Property(recipe => recipe.YieldBatchUnitText).HasMaxLength(RecipeParseLengths.UnitText);
        builder.Property(recipe => recipe.Difficulty).HasMaxLength(RecipeLengths.Code);
        builder.Property(recipe => recipe.TesterNotes).HasMaxLength(RecipeLengths.TesterNotes);

        // Every recipe has a source. The default is what the migration backfills: until RP.1.7 only the editors'
        // route created recipes, and an editor's recipe is editorial.
        builder.Property(recipe => recipe.Source).IsRequired().HasMaxLength(RecipeLengths.Code)
            .HasDefaultValue(RecipeSources.Editorial);

        // What an account's deletion finds the recipes it wrote by (PC-137). Not an IAccountOwned filter: a published
        // recipe is every visitor's to read (PC-88).
        builder.HasIndex(recipe => recipe.AuthorAccountId).HasDatabaseName("IX_Recipes_Author");
        builder.Property(recipe => recipe.CreatedAt).IsRequired();
        builder.Property(recipe => recipe.UpdatedAt).IsRequired();
        builder.Property(recipe => recipe.Version).IsConcurrencyToken();

        // The public read: one seek on the slug a visitor asked for. Unique here as well as over every slug ever
        // issued (UX_RecipeSlugs), because this column is what the read answers from.
        builder.HasIndex(recipe => recipe.Slug).IsUnique().HasDatabaseName("UX_Recipes_Slug");

        // The editors' list and, later, the sitemap: published recipes, newest first.
        builder.HasIndex(recipe => new { recipe.Status, recipe.PublishedAt })
            .HasDatabaseName("IX_Recipes_Status_PublishedAt");

        builder.HasMany(recipe => recipe.Gallery).WithOne()
            .HasForeignKey(item => item.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(recipe => recipe.Slugs).WithOne()
            .HasForeignKey(slug => slug.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(recipe => recipe.IngredientGroups).WithOne()
            .HasForeignKey(group => group.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(recipe => recipe.StepGroups).WithOne()
            .HasForeignKey(group => group.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RecipeSlugConfiguration : IEntityTypeConfiguration<RecipeSlug>
{
    public void Configure(EntityTypeBuilder<RecipeSlug> builder)
    {
        builder.ToTable("RecipeSlugs");

        // The slug is the key: uniqueness is over every slug any recipe has ever had, so a rename never frees the
        // old one for someone else and a link written down years ago still leads somewhere.
        builder.HasKey(slug => slug.Slug).HasName("UX_RecipeSlugs");
        builder.Property(slug => slug.Slug).HasMaxLength(RecipeLengths.Slug);
        builder.Property(slug => slug.IsCurrent).IsRequired();
        builder.Property(slug => slug.CreatedAt).IsRequired();

        // Exactly one current slug per recipe, enforced by the database rather than by the code that writes it.
        builder.HasIndex(slug => slug.RecipeId)
            .IsUnique()
            .HasFilter("[IsCurrent] = 1")
            .HasDatabaseName("UX_RecipeSlugs_Recipe_Current");
    }
}

internal sealed class RecipeGalleryItemConfiguration : IEntityTypeConfiguration<RecipeGalleryItem>
{
    public void Configure(EntityTypeBuilder<RecipeGalleryItem> builder)
    {
        builder.ToTable("RecipeGalleryItems");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();

        builder.Property(item => item.AssetId).IsRequired();
        builder.Property(item => item.Position).IsRequired();
        builder.Property(item => item.CreatedAt).IsRequired();

        // The gallery in order, read with the recipe.
        builder.HasIndex(item => new { item.RecipeId, item.Position }).IsUnique()
            .HasDatabaseName("UX_RecipeGalleryItems_Recipe_Position");

        // One picture appears in a gallery once: the same photograph twice is a mistake, not a choice.
        builder.HasIndex(item => new { item.RecipeId, item.AssetId }).IsUnique()
            .HasDatabaseName("UX_RecipeGalleryItems_Recipe_Asset");
    }
}
