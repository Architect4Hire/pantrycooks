using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Domain.Managers.Reviews;

internal sealed class RecipeReviewConfiguration : IEntityTypeConfiguration<RecipeReview>
{
    public void Configure(EntityTypeBuilder<RecipeReview> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeReviews");
        builder.HasKey(review => review.Id);
        builder.Property(review => review.Id).ValueGeneratedNever();

        builder.Property(review => review.BodyState).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(review => review.Body).HasMaxLength(ReviewLengths.Body);
        builder.Property(review => review.PublishedBody).HasMaxLength(ReviewLengths.Body);

        // The moderator's words, bounded as the queue's reason is: the same sentence is written to both, and one the
        // queue would refuse must not be accepted here (RP.3.1, RP.3.2).
        builder.Property(review => review.BodyReason).HasMaxLength(ModerationLengths.Reason);
        builder.Property(review => review.Version).IsConcurrencyToken();

        // One rating per account per recipe, enforced by the database: two requests racing to rate the same recipe
        // collide here rather than making a second row, and the loser is retried as the replace it always was.
        // Filtered to a row that still has an author, because an account's erasure clears the key and keeps the row
        // (AccountErasure.Anonymize) — several anonymised ratings of one recipe are the ordinary end state.
        builder.HasIndex(review => new { review.RecipeId, review.AuthorAccountId })
            .IsUnique()
            .HasFilter("[AuthorAccountId] IS NOT NULL")
            .HasDatabaseName("UX_RecipeReviews_RecipeAccount");

        // The public page: one recipe's reviews, most recently changed first, and the author's own read of one.
        builder.HasIndex(review => new { review.RecipeId, review.UpdatedAt, review.Id })
            .HasDatabaseName("IX_RecipeReviews_Recipe");

        // An account's erasure finds everything it rated, and the daily allowance counts its own rows.
        builder.HasIndex(review => new { review.AuthorAccountId, review.UpdatedAt })
            .HasDatabaseName("IX_RecipeReviews_Author");
    }
}

internal sealed class RecipeRatingSummaryConfiguration : IEntityTypeConfiguration<RecipeRatingSummary>
{
    public void Configure(EntityTypeBuilder<RecipeRatingSummary> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeRatingSummaries");
        builder.HasKey(summary => summary.RecipeId);
        builder.Property(summary => summary.RecipeId).ValueGeneratedNever();

        // The nightly pass reads the recipes it has looked at least recently first.
        builder.HasIndex(summary => summary.ReconciledAt).HasDatabaseName("IX_RecipeRatingSummaries_Reconciled");
    }
}

internal sealed class CommunityRecipeConfiguration : IEntityTypeConfiguration<CommunityRecipe>
{
    public void Configure(EntityTypeBuilder<CommunityRecipe> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Recipes");
        builder.HasKey(recipe => recipe.RecipeId);
        builder.Property(recipe => recipe.RecipeId).ValueGeneratedNever();

        builder.Property(recipe => recipe.Title).IsRequired().HasMaxLength(ReviewLengths.RecipeTitle);
        builder.Property(recipe => recipe.Slug).IsRequired().HasMaxLength(ReviewLengths.RecipeSlug);

        // A profile's recipes: this account's, newest first (CM-08, RP.3.9). The erasure finds them by the same
        // index, to clear the author off every one.
        builder.HasIndex(recipe => new { recipe.AuthorAccountId, recipe.PublishedAt, recipe.RecipeId })
            .HasDatabaseName("IX_Recipes_Author");
    }
}

internal sealed class CommunityBackfillConfiguration : IEntityTypeConfiguration<CommunityBackfill>
{
    public void Configure(EntityTypeBuilder<CommunityBackfill> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Backfills");
        builder.HasKey(progress => progress.Name);
        builder.Property(progress => progress.Name).HasMaxLength(ModerationLengths.Code);
    }
}
