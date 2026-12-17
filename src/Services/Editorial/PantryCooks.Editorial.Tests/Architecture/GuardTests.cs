extern alias EditorialWorker;

using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Editorial.Api.Controllers;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain;
using PantryCooks.Editorial.Domain.Managers.DataRights;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Editorial",
            typeof(CmsController).Assembly,
            typeof(EditorialDbContext).Assembly,
            typeof(EditorialService).Assembly,
            typeof(EditorialWorker::PantryCooks.Editorial.Worker.Hosting.ScheduledPublishSweep).Assembly));
}

/// <summary>
/// The desk's own invariants, read from the model rather than from a comment claiming them.
/// </summary>
public class WorkflowPersistenceTests
{
    [Fact]
    public void The_version_is_a_concurrency_token_so_the_database_settles_a_race()
    {
        // Two members of the desk acting on one reading is the ordinary case, not an edge: the version is compared by
        // the UPDATE's own WHERE, so the loser writes nothing. Reading it and comparing it in memory would let both
        // commit, and both audit rows claim a transition from the same state.
        using var context = new EditorialDbContext(
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<EditorialDbContext>().UseSqlServer().Options);

        var version = context.Model
            .FindEntityType(typeof(EditorialItem))!
            .FindProperty(nameof(EditorialItem.Version))!;

        Assert.True(version.IsConcurrencyToken);
    }
}

/// <summary>Everything it stores is in <c>editorial</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<EditorialDbContext>());
}

/// <summary>
/// Every table is on the account-data list. Who wrote each piece is the first thing Editorial has held about anyone,
/// and the row stays and loses the byline.
/// </summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<EditorialDbContext>(EditorialAccountData.Tables));
}

/// <summary>
/// The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>, and what it consumes is what the
/// AppHost subscribes it to, filter by filter.
/// </summary>
public class EventContractTests
{
    [Fact]
    public void The_messages_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(EditorialService).Assembly, EditorialDomain.ServiceName));

    [Fact]
    public void Its_subscriptions_are_declared_in_the_app_host()
    {
        var appHost = Repository.AppHostWithoutComments();
        var compact = string.Concat(appHost.Where(character => !char.IsWhiteSpace(character)));

        // Its own topic, declared with Identity as its first subscriber: Editorial's one message today is its answer
        // to an account's deletion. Editorial.ArticlePublished is RP.4.4's, and a topic's events are declared with
        // the subscriber that reads them (PC-18).
        Assert.Contains(
            "AddEventTopic(\"editorial\",firstSubscriber:\"identity\",ordered:false,\"Editorial.AccountDataErased.v1\")",
            compact,
            StringComparison.Ordinal);

        // And its own subscription on Identity's topic, filtered to the one event it handles.
        Assert.Contains(
            "AddSubscriber(\"editorial\",ordered:false,\"Identity.AccountDeletionRequested.v1\")",
            compact,
            StringComparison.Ordinal);
    }
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>
    /// The conflicts no retry cures. A slug another piece holds and a piece that has moved on are both answered by
    /// changing the request or by reading the piece again, never by sending the same thing twice.
    /// </summary>
    public static readonly string[] ReviewedStateConflicts =
        [EditorialErrorCodes.SlugTaken, EditorialErrorCodes.StateConflict];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(EditorialErrorCodes).Assembly, ReviewedStateConflicts));
}

internal static class Repository
{
    public static string AppHostWithoutComments() =>
        string.Join(
            '\n',
            File.ReadAllText(Path.Combine(Root(), "src", "AppHost", "PantryCooks.AppHost", "AppHost.cs"))
                .Split('\n')
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    public static string Root([System.Runtime.CompilerServices.CallerFilePath] string path = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(path)!);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PantryCooks.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
