using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Commerce.Api.Controllers;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain;
using PantryCooks.Commerce.Domain.Managers.DataRights;
using PantryCooks.Commerce.Domain.Managers.Affiliates;

namespace PantryCooks.Commerce.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Commerce",
            typeof(AffiliatesController).Assembly,
            typeof(CommerceDbContext).Assembly,
            typeof(CommerceService).Assembly));
}

/// <summary>Everything it stores is in <c>commerce</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<CommerceDbContext>());
}

/// <summary>
/// Every table is on the account-data list. The links are nobody's; who changed one is the audit log's.
/// </summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<CommerceDbContext>(CommerceAccountData.Tables));
}

/// <summary>
/// The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>, and what it consumes is what the
/// AppHost subscribes it to, filter by filter.
/// </summary>
public class EventContractTests
{
    [Fact]
    public void The_messages_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(CommerceService).Assembly, CommerceDomain.ServiceName));

    [Fact]
    public void Its_subscriptions_are_declared_in_the_app_host()
    {
        var appHost = Repository.AppHostWithoutComments();
        var compact = string.Concat(appHost.Where(character => !char.IsWhiteSpace(character)));

        // Its own topic, declared with Identity as its first subscriber: its one message is its answer to an account's
        // deletion.
        Assert.Contains(
            "AddEventTopic(\"commerce\",firstSubscriber:\"identity\",ordered:false,\"Commerce.AccountDataErased.v1\")",
            compact,
            StringComparison.Ordinal);

        // And its own subscription on Identity's topic, filtered to the one event it handles.
        Assert.Contains(
            "identityEvents.AddSubscriber(\"commerce\",ordered:false,\"Identity.AccountDeletionRequested.v1\")",
            compact,
            StringComparison.Ordinal);

        // And on Catalog's, filtered to the two facts its copy is kept from.
        Assert.Contains(
            "catalogEvents.AddSubscriber(\"commerce\",ordered:false,\"Catalog.TaxonomyTermChanged.v1\",\"Catalog.IngredientChanged.v1\")",
            compact,
            StringComparison.Ordinal);
    }
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>None: the one conflict a link has is a stale read, which is classified on the code itself.</summary>
    public static readonly string[] ReviewedStateConflicts = [];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(AffiliateErrorCodes).Assembly, ReviewedStateConflicts));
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
