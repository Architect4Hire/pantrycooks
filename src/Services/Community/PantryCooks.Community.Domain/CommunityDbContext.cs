using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Domain;

/// <summary>
/// The Community service's context, in the <c>community</c> schema (RP.3.2, RP.3.7): the moderation queue and every
/// decision taken on it, every account's ratings and reviews with each recipe's figures, Community's copy of the
/// published recipes, and the outbox, inbox, idempotency, admin-audit and funnel tables every service has. Made-its,
/// Q&amp;A, profiles, follows and collections arrive with their own prompts.
/// </summary>
/// <remarks>
/// What Community holds about a person is who submitted a queued item, who decided about it, and who rated a recipe.
/// None is an <c>IAccountOwned</c> entity: a moderator reads every account's items and a public page shows every
/// account's reviews, which a query filter on the caller's own account would hide (the reason published content is
/// not either, PC-88); the route's <c>Moderator</c> policy decides who may read the queue, and a review's own route
/// resolves the account from the session. All three are listed in
/// <see cref="Managers.DataRights.CommunityAccountData.Tables"/> as cleared and kept (RP.0.8).
/// </remarks>
public sealed class CommunityDbContext(DbContextOptions<CommunityDbContext> options) : ServiceDbContext(options)
{
    public const string SchemaName = "community";

    public override string Schema => SchemaName;

    /// <summary>One thing waiting to be judged, or judged (AD-02).</summary>
    internal DbSet<ModerationItem> ModerationItems => Set<ModerationItem>();

    /// <summary>Every decision ever taken on an item, oldest first.</summary>
    internal DbSet<ModerationDecisionRow> ModerationDecisions => Set<ModerationDecisionRow>();

    /// <summary>What a model found in an item (AI-07, RP.3.4). A reading of it; it decides nothing.</summary>
    internal DbSet<ModerationScore> ModerationScores => Set<ModerationScore>();

    /// <summary>One account's rating of one recipe, with the words it may carry (CM-03, RP.3.7).</summary>
    internal DbSet<RecipeReview> RecipeReviews => Set<RecipeReview>();

    /// <summary>Each recipe's rating count and sum, from which its average is divided.</summary>
    internal DbSet<RecipeRatingSummary> RecipeRatingSummaries => Set<RecipeRatingSummary>();

    /// <summary>Community's copy of the published recipes: what a rating is allowed against.</summary>
    internal DbSet<CommunityRecipe> Recipes => Set<CommunityRecipe>();

    /// <summary>How far a fill of that copy has read.</summary>
    internal DbSet<CommunityBackfill> Backfills => Set<CommunityBackfill>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new ModerationItemConfiguration());
        modelBuilder.ApplyConfiguration(new ModerationDecisionConfiguration());
        modelBuilder.ApplyConfiguration(new ModerationScoreConfiguration());
        modelBuilder.ApplyConfiguration(new ModerationScoreFlagConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeReviewConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeRatingSummaryConfiguration());
        modelBuilder.ApplyConfiguration(new CommunityRecipeConfiguration());
        modelBuilder.ApplyConfiguration(new CommunityBackfillConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class CommunityDesignTimeFactory : ServiceDesignTimeDbContextFactory<CommunityDbContext>;
