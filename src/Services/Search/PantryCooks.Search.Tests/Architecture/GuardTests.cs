extern alias SearchWorker;

using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Search.Api.Controllers;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain;
using PantryCooks.Search.Domain.Managers.DataRights;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Search",
            typeof(SearchController).Assembly,
            typeof(SearchDbContext).Assembly,
            typeof(SearchService).Assembly,
            typeof(SearchWorker::PantryCooks.Search.Worker.Consumers.IndexRecipesConsumer).Assembly));
}

/// <summary>Everything it stores is in <c>search</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<SearchDbContext>());
}

/// <summary>Every table is on the account-data list, each as holding none: Search holds published content and reference data.</summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<SearchDbContext>(SearchAccountData.Tables));
}

/// <summary>
/// The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>: no event yet, and the two commands on
/// its own queue (RP.1.13). And what it consumes is what the AppHost subscribes it to, filter by filter —
/// <c>Recipes.RecipeHidden.v1</c> among them since RP.3.2, which takes a recipe that has left the public out of the
/// index.
/// </summary>
public class EventContractTests
{
    [Fact]
    public void The_messages_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(SearchService).Assembly, SearchDomain.ServiceName));

    [Fact]
    public void Its_queue_and_its_subscriptions_are_declared_in_the_app_host()
    {
        var appHost = Repository.AppHostWithoutComments();
        var compact = string.Concat(appHost.Where(character => !char.IsWhiteSpace(character)));

        // Its commands' queue, declared with the others.
        Assert.Contains($"\"{SearchService.IndexingQueue}\"", compact, StringComparison.Ordinal);

        // A subscription on each topic it reads, filtered to exactly the events its Program subscribes to.
        Assert.Contains(
            "AddSubscriber(\"search\",ordered:false,\"Recipes.RecipeVersionPublished.v1\",\"Recipes.RecipeHidden.v1\","
            + "\"Recipes.RecipeViewsRanked.v1\")",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "AddSubscriber(\"search\",ordered:false,\"Catalog.TaxonomyTermChanged.v1\",\"Catalog.IngredientChanged.v1\")",
            compact,
            StringComparison.Ordinal);
    }
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes"). Search has none.</summary>
public class ProblemCatalogTests
{
    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(SearchErrorCodes).Assembly, []));
}

/// <summary>
/// Both of Search's hosts add the same domain, so both must be able to build it (RP.1.17).
/// </summary>
/// <remarks>
/// <para>
/// Search's data layer takes Recipes' and Catalog's typed internal clients, because the Api's backfills read through
/// it (PC-179). Only the Api registered them, so in the **Worker** nothing in Search's domain could be resolved at
/// all: <c>IndexBootstrap</c> failed on its first line, caught its own exception, and retried for ever — the index
/// was never created and every search answered 503, from RP.1.13 until this was found.
/// </para>
/// <para>
/// Nothing caught it because the tests compose the domain themselves and replace both gateways with fakes
/// (<c>SearchHost</c>), so the graph a host really builds was never built in a test. This reads the two hosts
/// instead: whatever internal clients one registers, the other registers too.
/// </para>
/// </remarks>
public class HostCompositionTests
{
    [Fact]
    public void Both_hosts_register_every_internal_client_the_domain_needs()
    {
        var api = Repository.Program("PantryCooks.Search.Api");
        var worker = Repository.Program("PantryCooks.Search.Worker");

        var clients = InternalClients(api);
        Assert.NotEmpty(clients);
        Assert.Equal(clients, InternalClients(worker));

        // And the identity those clients are minted against, which both hosts are given by `AddPantryWorker`.
        Assert.Contains("AddServiceIdentity", worker, StringComparison.Ordinal);
    }

    /// <summary>The typed internal clients a host registers, in order.</summary>
    private static List<string> InternalClients(string program) =>
        [.. System.Text.RegularExpressions.Regex
            .Matches(program, @"AddInternalServiceClient<(?<client>\w+)>")
            .Select(match => match.Groups["client"].Value)
            .Order(StringComparer.Ordinal)];
}

internal static class Repository
{
    /// <summary>One host's <c>Program.cs</c>, comments left out.</summary>
    public static string Program(string project) =>
        string.Join(
            '\n',
            File.ReadAllText(Path.Combine(Root(), "src", "Services", "Search", project, "Program.cs"))
                .Split('\n')
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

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
