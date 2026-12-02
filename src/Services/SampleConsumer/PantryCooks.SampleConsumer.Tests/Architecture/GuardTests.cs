using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.SampleConsumer.Api.Controllers;
using PantryCooks.SampleConsumer.Contracts;
using PantryCooks.SampleConsumer.Domain;

namespace PantryCooks.SampleConsumer.Tests.Architecture;

/// <summary>
/// The service's boundary, read from its compiled assemblies: it reaches the publisher through its Contracts only
/// (<c>.claude/rules/services.md</c>).
/// </summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "SampleConsumer",
            typeof(PongsController).Assembly,
            typeof(SampleConsumerDbContext).Assembly,
            typeof(SampleConsumerService).Assembly));
}

/// <summary>Its projection, inbox and migration history are in <c>sampleconsumer</c>.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<SampleConsumerDbContext>());
}

/// <summary>It publishes nothing; the reviewed snapshot is an empty list, and stays one until it does.</summary>
public class EventContractTests
{
    [Fact]
    public void The_published_events_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(SampleConsumerService).Assembly, SampleConsumerDomain.ServiceName));
}

public class ProblemCatalogTests
{
    public static readonly string[] ReviewedStateConflicts = [];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(PongErrorCodes).Assembly, ReviewedStateConflicts));
}
