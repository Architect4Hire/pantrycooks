using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Domain;

/// <summary>
/// The Community service's context, in the <c>community</c> schema (RP.3.2): the moderation queue and every decision
/// taken on it, and the outbox, inbox, idempotency, admin-audit and funnel tables every service has. Ratings,
/// reviews, made-its, Q&amp;A, profiles, follows and collections arrive with their own prompts.
/// </summary>
/// <remarks>
/// What Community holds about a person is who submitted a queued item and who decided about it. Neither is an
/// <c>IAccountOwned</c> entity: a moderator reads every account's items, which a query filter on the caller's own
/// account would hide (the reason published content is not either, PC-88), and the route's <c>Moderator</c> policy is
/// what decides who may read the queue. Both are listed in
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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new ModerationItemConfiguration());
        modelBuilder.ApplyConfiguration(new ModerationDecisionConfiguration());
        modelBuilder.ApplyConfiguration(new ModerationScoreConfiguration());
        modelBuilder.ApplyConfiguration(new ModerationScoreFlagConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class CommunityDesignTimeFactory : ServiceDesignTimeDbContextFactory<CommunityDbContext>;
