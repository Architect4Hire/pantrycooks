using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Idempotency;
using PantryCooks.BuildingBlocks.Persistence.Inbox;
using PantryCooks.BuildingBlocks.Persistence.Outbox;

namespace PantryCooks.BuildingBlocks.Persistence;

/// <summary>
/// The base of every service's <c>&lt;Name&gt;DbContext</c>: everything it maps lives in <see cref="Schema"/>, its
/// own schema of the one shared database, beside the outbox, inbox, idempotency, analytics and admin-audit tables
/// every service has (<c>.claude/rules/services.md</c>, "Data ownership").
/// </summary>
/// <remarks>
/// <para>
/// A derived context overrides <see cref="OnModelCreating"/>, calls the base first, and maps its own entities
/// without naming a schema; <c>SchemaOwnershipTests</c> fails on any entity, table or migration statement outside
/// <see cref="Schema"/>. The migration history table is placed in the schema by the options
/// (<see cref="ServicePersistence.UseServiceSqlServer"/>), so it is never <c>dbo.__EFMigrationsHistory</c> shared by
/// eleven services.
/// </para>
/// <para>
/// Household- and account-owned entities add their global query filters in the derived context
/// (<c>.claude/rules/tenancy.md</c>, "Persistence"); the transport tables here are not owner-scoped.
/// </para>
/// </remarks>
public abstract class ServiceDbContext(DbContextOptions options) : DbContext(options)
{
    /// <summary>The schema this service owns, named in the service catalog.</summary>
    public abstract string Schema { get; }

    // Internal: the transport tables are the building blocks' to write. A service publishes through IOutbox, is
    // made idempotent by the consumer host and the idempotency executor, and never touches these rows itself.
    internal DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    internal DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    internal DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    /// <summary>The funnel's rows (RP.0.11): written by the analytics writer, swept by it, read by a report.</summary>
    internal DbSet<AnalyticsEventRow> AnalyticsEvents => Set<AnalyticsEventRow>();

    /// <summary>
    /// The admin audit log's rows (RP.3.1, AD-09): written by <c>IAdminAuditLog</c> in the transaction of the change
    /// they describe, read by the service's audit view, and never changed or deleted — the database refuses it, save
    /// for an account's deletion clearing the actor.
    /// </summary>
    internal DbSet<AdminAuditEntryRow> AdminAuditEntries => Set<AdminAuditEntryRow>();

    /// <summary>Set by <see cref="IOutbox"/> and cleared by the interceptor that wakes the dispatcher on commit.</summary>
    internal bool OutboxRowsAdded { get; set; }

    /// <summary>The last <c>OccurredAt</c> this context gave an outbox row, so the next is always later.</summary>
    internal DateTimeOffset LastOutboxOccurredAt { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new IdempotencyRecordConfiguration());
        modelBuilder.ApplyConfiguration(new AnalyticsEventRowConfiguration());
        modelBuilder.ApplyConfiguration(new AdminAuditEntryRowConfiguration());

        base.OnModelCreating(modelBuilder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // SQLite, which the services' tests run on, cannot order or compare DateTimeOffset columns in SQL. Stored
        // there as UTC ticks — every instant here is UTC — each comparison the dispatcher and the idempotency store
        // make translates, at the full 100 ns precision SQL Server's datetimeoffset keeps (EF's own binary
        // converter drops below 100 µs, which would merge an ordered stream's neighbours). SQL Server keeps its
        // native type.
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        }

        base.ConfigureConventions(configurationBuilder);
    }
}

/// <summary>A UTC instant as its ticks: sortable, and exact to the tick.</summary>
internal sealed class UtcTicksConverter() : ValueConverter<DateTimeOffset, long>(
    instant => instant.UtcTicks,
    ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
