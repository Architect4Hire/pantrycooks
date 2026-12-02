using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.SamplePublisher.Api.Controllers;
using PantryCooks.SamplePublisher.Contracts;
using PantryCooks.SamplePublisher.Domain;
using PantryCooks.SamplePublisher.Domain.Managers.Pings;

namespace PantryCooks.SamplePublisher.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "SamplePublisher",
            typeof(PingsController).Assembly,
            typeof(SamplePublisherDbContext).Assembly,
            typeof(PingedV1).Assembly));
}

/// <summary>Everything it stores is in <c>samplepublisher</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<SamplePublisherDbContext>());
}

/// <summary>The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>.</summary>
public class EventContractTests
{
    [Fact]
    public void The_published_events_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(PingedV1).Assembly, SamplePublisherDomain.ServiceName));
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>Conflicts no retry cures, reviewed one by one. None yet.</summary>
    public static readonly string[] ReviewedStateConflicts = [];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(PingErrorCodes).Assembly, ReviewedStateConflicts));
}
