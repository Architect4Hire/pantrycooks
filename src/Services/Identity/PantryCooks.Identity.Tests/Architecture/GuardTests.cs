using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Api.Controllers;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Managers.Accounts;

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

/// <summary>The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>: none yet.</summary>
public class EventContractTests
{
    [Fact]
    public void The_published_events_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(SessionAccount).Assembly, IdentityDomain.ServiceName));
}

/// <summary>
/// The migrations say what the model says. A configuration changed without a migration is a schema that differs
/// between a developer's SQLite tests and the deployed database, which is how the Pantry family subject's
/// address index could have drifted (RP.0.6, PC-41).
/// </summary>
public class MigrationDriftTests
{
    [Fact]
    public void The_model_has_no_change_that_a_migration_has_not_captured()
    {
        var builder = new DbContextOptionsBuilder<IdentityDbContext>();
        builder.UseServiceSqlServer(connectionString: null, IdentityDbContext.SchemaName);

        using var context = new IdentityDbContext(builder.Options);

        Assert.False(context.Database.HasPendingModelChanges());
    }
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
