using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.SamplePublisher.Domain.Managers.Pings;

namespace PantryCooks.SamplePublisher.Domain;

// THROWAWAY (RP.0.3): deleted with the sample services by the first real service (RP.0.5).

/// <summary>The sample publisher's context: its pings, and the outbox they are published through.</summary>
public sealed class SamplePublisherDbContext(DbContextOptions<SamplePublisherDbContext> options) : ServiceDbContext(options)
{
    public const string SchemaName = "samplepublisher";

    public override string Schema => SchemaName;

    public DbSet<Ping> Pings => Set<Ping>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new PingConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class SamplePublisherDesignTimeFactory : ServiceDesignTimeDbContextFactory<SamplePublisherDbContext>;
