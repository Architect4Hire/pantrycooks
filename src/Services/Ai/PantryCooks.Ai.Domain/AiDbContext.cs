using Microsoft.EntityFrameworkCore;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.Ai.Domain.Managers;
using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.Ai.Domain;

/// <summary>
/// The AI service's context, in the <c>ai</c> schema (RP.3.3): one account's allowance and the periods it is spent
/// over, the hold every provider call is taken against, the tasks that were asked for, and the provenance of each
/// call — beside the outbox, inbox, idempotency, admin-audit and funnel tables every service has.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing a model wrote or was sent is in this schema.</b> There is no column for a prompt, a rendered envelope
/// or an answer (<c>.claude/rules/ai.md</c>: prompt bodies, receipts, allergens and generated content are not logged
/// by default), and a capability's result belongs to the service that asked for it. A template is named by its id,
/// its version and the checksum of its body, which is how an answer stays explainable without one being stored.
/// </para>
/// <para>
/// Every table here is <see cref="IAccountOwned"/>, so each carries a global query filter on the caller's account and
/// a write for another account is refused (<c>IdentityDbContext</c>'s rule, PC-45, and the recipe box's, RP.1.19). An
/// AI task is nearly always run by a worker rather than by the account itself, so a run declares the account it is
/// acting for from the revalidated message before reading anything
/// (<see cref="Managers.IAiAccountContext"/>, PC-272) rather than stepping around the filter. The one path that does step around it is the erasure, which acts for an account that is going.
/// </para>
/// <para>
/// All of it is an account's own data, so the AI service is a participant in an account's deletion (PC-53) and
/// answers with <c>Ai.AccountDataErased</c>. Every table it maps is listed in
/// <see cref="Managers.DataRights.AiAccountData.Tables"/> with what the deletion does to it (RP.0.8); the guard tests
/// fail on a table that is not.
/// </para>
/// </remarks>
public sealed class AiDbContext : ServiceDbContext
{
    public const string SchemaName = "ai";

    private readonly IAiAccountContext? account;

    /// <summary>For the MigrationService and design time, where there is no caller and no owned row is read.</summary>
    public AiDbContext(DbContextOptions<AiDbContext> options)
        : base(options)
    {
    }

    /// <summary>For a request or a handler: every row is filtered to the account being acted for.</summary>
    public AiDbContext(DbContextOptions<AiDbContext> options, IAiAccountContext account)
        : base(options) => this.account = account;

    public override string Schema => SchemaName;

    /// <summary>
    /// The account the rows are filtered to: the session's, the on-behalf-of account of a service token, or the one a
    /// worker set before it read anything. Read by the query filter on every query, so a context follows its caller.
    /// </summary>
    private Guid? OwnerAccountId => account?.AccountId;

    /// <summary>One account's own allowance settings, where they differ from the deployment's.</summary>
    internal DbSet<AiAllowance> Allowances => Set<AiAllowance>();

    /// <summary>One account's allowance for one period, with what is held and what is spent.</summary>
    internal DbSet<AiAllowancePeriod> AllowancePeriods => Set<AiAllowancePeriod>();

    /// <summary>The reservation every provider call is made under.</summary>
    internal DbSet<AiHold> Holds => Set<AiHold>();

    /// <summary>One piece of AI work, as the AI service records it.</summary>
    internal DbSet<AiTask> Tasks => Set<AiTask>();

    /// <summary>One provider attempt: what it cost and which exact prompt body produced it.</summary>
    internal DbSet<AiCallRecord> CallRecords => Set<AiCallRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new AiAllowanceConfiguration());
        modelBuilder.ApplyConfiguration(new AiAllowancePeriodConfiguration());
        modelBuilder.ApplyConfiguration(new AiHoldConfiguration());
        modelBuilder.ApplyConfiguration(new AiTaskConfiguration());
        modelBuilder.ApplyConfiguration(new AiCallRecordConfiguration());

        // No account, no rows. Every table in this schema is one account's own.
        modelBuilder.Entity<AiAllowance>()
            .HasQueryFilter(row => OwnerAccountId != null && row.AccountId == OwnerAccountId);
        modelBuilder.Entity<AiAllowancePeriod>()
            .HasQueryFilter(row => OwnerAccountId != null && row.AccountId == OwnerAccountId);
        modelBuilder.Entity<AiHold>()
            .HasQueryFilter(row => OwnerAccountId != null && row.AccountId == OwnerAccountId);
        modelBuilder.Entity<AiTask>()
            .HasQueryFilter(row => OwnerAccountId != null && row.AccountId == OwnerAccountId);
        modelBuilder.Entity<AiCallRecord>()
            .HasQueryFilter(row => OwnerAccountId != null && row.AccountId == OwnerAccountId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RefuseWritesForAnotherAccount();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RefuseWritesForAnotherAccount();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// The query filter guards reads; this guards writes (<c>IdentityDbContext</c>'s rule, PC-45). An account-owned
    /// row is added or changed only for the account being acted for, so a layer that passed the wrong id, or a worker
    /// that started a run without setting the caller, fails loudly here instead of charging somebody else's
    /// allowance. Deletes are left to erasure, which acts for an account that is going.
    /// </summary>
    private void RefuseWritesForAnotherAccount()
    {
        var owner = OwnerAccountId;

        foreach (var entry in ChangeTracker.Entries<IAccountOwned>())
        {
            if (entry.State is Microsoft.EntityFrameworkCore.EntityState.Added
                    or Microsoft.EntityFrameworkCore.EntityState.Modified
                && entry.Entity.AccountId != owner)
            {
                throw new InvalidOperationException(
                    $"A {entry.Metadata.ClrType.Name} may be written only for the account being acted for.");
            }
        }
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class AiDesignTimeFactory : ServiceDesignTimeDbContextFactory<AiDbContext>;
