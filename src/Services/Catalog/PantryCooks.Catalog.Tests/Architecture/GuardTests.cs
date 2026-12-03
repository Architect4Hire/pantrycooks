using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Api.Controllers;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain;
using PantryCooks.Catalog.Domain.Managers.DataRights;
using PantryCooks.Catalog.Domain.Managers.Ingredients;

namespace PantryCooks.Catalog.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Catalog",
            typeof(CatalogController).Assembly,
            typeof(CatalogDbContext).Assembly,
            typeof(CatalogService).Assembly));
}

/// <summary>Everything it stores is in <c>catalog</c>, its seeded reference tables and migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<CatalogDbContext>());
}

/// <summary>Every table is on the account-data list, each as holding no account data: the catalogue is platform data.</summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<CatalogDbContext>(CatalogAccountData.Tables));
}

/// <summary>The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>: none yet (PC-60).</summary>
public class EventContractTests
{
    [Fact]
    public void The_published_events_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(CatalogService).Assembly, CatalogDomain.ServiceName));
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>
    /// Conflicts no retry cures, reviewed one by one: a key or a word another ingredient already has, an ingredient
    /// that has been merged away, and two ingredients that disagree about an allergen. Each needs an editor to change
    /// something, not a second attempt.
    /// </summary>
    public static readonly string[] ReviewedStateConflicts =
    [
        CatalogErrorCodes.KeyTaken,
        CatalogErrorCodes.TermTaken,
        CatalogErrorCodes.Merged,
        CatalogErrorCodes.MergeAllergenConflict,
    ];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(CatalogErrorCodes).Assembly, ReviewedStateConflicts));
}
