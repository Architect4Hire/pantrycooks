using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Api.Controllers;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Identity",
            typeof(AccountController).Assembly,
            typeof(IdentityDbContext).Assembly,
            typeof(SessionAccount).Assembly));
}

/// <summary>Everything it stores is in <c>identity</c>, ASP.NET Core Identity's tables and its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<IdentityDbContext>());
}

/// <summary>
/// Every table is on the account-data list, with what deletion does to it and what the export carries (RP.0.8): a new
/// table that holds account data fails here until deletion and the export account for it.
/// </summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<IdentityDbContext>(IdentityAccountData.Tables));
}

/// <summary>The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>: none yet.</summary>
public class EventContractTests
{
    [Fact]
    public void The_published_events_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(SessionAccount).Assembly, IdentityDomain.ServiceName));
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>Conflicts no retry cures, reviewed one by one. None yet.</summary>
    public static readonly string[] ReviewedStateConflicts = [];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(AccountErrorCodes).Assembly, ReviewedStateConflicts));
}
