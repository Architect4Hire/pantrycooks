using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Domain;

/// <summary>
/// The Community service's context, in the <c>community</c> schema (RP.3.2, RP.3.7): the moderation queue and every
/// decision taken on it, every account's ratings and reviews with each recipe's figures, Community's copy of the
/// published recipes, and the outbox, inbox, idempotency, admin-audit and funnel tables every service has. Made-its,
/// Q&amp;A, profiles, follows and collections arrive with their own prompts.
/// </summary>
/// <remarks>
/// What Community holds about a person is who submitted a queued item, who decided about it, who rated a recipe, who
/// said they made one, and who uploaded a photograph on a check-in. None is an <c>IAccountOwned</c> entity: a
/// moderator reads every account's items and a public page shows every account's reviews and check-ins, which a query
/// filter on the caller's own account would hide (the reason published content is not either, PC-88); the route's
/// <c>Moderator</c> policy decides who may read the queue, and an account's own routes resolve the account from the
/// session. Every one is listed in <see cref="Managers.DataRights.CommunityAccountData.Tables"/> with what the
/// deletion does to it (RP.0.8).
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

    /// <summary>One cook's "I made it" check-in, with what it shows (CM-04, RP.3.8).</summary>
    internal DbSet<RecipeMadeIt> RecipeMadeIts => Set<RecipeMadeIt>();

    /// <summary>The photographs on a check-in: Media asset ids and the place each holds.</summary>
    internal DbSet<RecipeMadeItPhoto> RecipeMadeItPhotos => Set<RecipeMadeItPhoto>();

    /// <summary>Community's projection of Media's ready pictures: what a gallery is drawn from.</summary>
    internal DbSet<CommunityPicture> Pictures => Set<CommunityPicture>();

    /// <summary>Their responsive renditions, as Media published them.</summary>
    internal DbSet<CommunityPictureRendition> PictureRenditions => Set<CommunityPictureRendition>();

    /// <summary>That an account's pictures are erased, so nothing of theirs is ever projected again (PC-101).</summary>
    internal DbSet<CommunityAccountErasure> AccountErasures => Set<CommunityAccountErasure>();

    /// <summary>One cook's public profile: the name, the sentence and the face they chose (CM-08, RP.3.9).</summary>
    internal DbSet<CommunityProfile> Profiles => Set<CommunityProfile>();

    /// <summary>One send of a profile's card to the moderators: what the daily allowance is counted from.</summary>
    internal DbSet<ProfileEdit> ProfileEdits => Set<ProfileEdit>();

    /// <summary>One member's report of one thing, which reopens it for a moderator (CM-13, RP.3.10).</summary>
    internal DbSet<ContentReport> ContentReports => Set<ContentReport>();

    /// <summary>That one cook will not be shown another's content, and vice versa (CM-13, RP.3.10).</summary>
    internal DbSet<AccountBlock> AccountBlocks => Set<AccountBlock>();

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
        modelBuilder.ApplyConfiguration(new RecipeMadeItConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeMadeItPhotoConfiguration());
        modelBuilder.ApplyConfiguration(new CommunityPictureConfiguration());
        modelBuilder.ApplyConfiguration(new CommunityPictureRenditionConfiguration());
        modelBuilder.ApplyConfiguration(new CommunityAccountErasureConfiguration());
        modelBuilder.ApplyConfiguration(new CommunityProfileConfiguration());
        modelBuilder.ApplyConfiguration(new ProfileEditConfiguration());
        modelBuilder.ApplyConfiguration(new ContentReportConfiguration());
        modelBuilder.ApplyConfiguration(new AccountBlockConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class CommunityDesignTimeFactory : ServiceDesignTimeDbContextFactory<CommunityDbContext>;
