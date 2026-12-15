using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Api.Controllers;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain;
using PantryCooks.Community.Domain.Managers.DataRights;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Community",
            typeof(ModerationController).Assembly,
            typeof(CommunityDbContext).Assembly,
            typeof(CommunityService).Assembly));
}

/// <summary>Everything it stores is in <c>community</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<CommunityDbContext>());
}

/// <summary>
/// Every table is on the account-data list. The queue is the first thing Community has held about anyone: who
/// submitted an item and who decided about it, both cleared and both rows kept.
/// </summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<CommunityDbContext>(CommunityAccountData.Tables));
}

/// <summary>
/// The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>, and what it consumes is what the
/// AppHost subscribes it to, filter by filter.
/// </summary>
public class EventContractTests
{
    [Fact]
    public void The_messages_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(CommunityService).Assembly, CommunityDomain.ServiceName));

    [Fact]
    public void Its_subscriptions_are_declared_in_the_app_host()
    {
        var appHost = Repository.AppHostWithoutComments();
        var compact = string.Concat(appHost.Where(character => !char.IsWhiteSpace(character)));

        // Its own topic, declared with Recipes as its first subscriber: a submitted recipe is published or hidden on
        // Community.ModerationDecided and nowhere else.
        Assert.Contains(
            "AddEventTopic(\"community\",firstSubscriber:\"recipes\",ordered:false,\"Community.ModerationDecided.v1\")",
            compact,
            StringComparison.Ordinal);

        // A subscription on each topic it reads, filtered to exactly the events its Program subscribes to: a
        // submitted recipe, and the publications and removals its copy of the public recipes is kept by (RP.3.7).
        Assert.Contains(
            "AddSubscriber(\"community\",ordered:false,\"Recipes.RecipeSubmitted.v1\",\"Recipes.RecipeVersionPublished.v1\","
            + "\"Recipes.RecipeHidden.v1\")",
            compact,
            StringComparison.Ordinal);

        // And Search's subscription to the rating figures every card draws (CM-03, RP.3.7).
        Assert.Contains(
            "AddSubscriber(\"search\",ordered:false,\"Community.RecipeRatingChanged.v1\")",
            compact,
            StringComparison.Ordinal);

        // And on the AI service's topic, for what a model found in the item it asked about and for the failure that
        // says it could not be read (AI-07, RP.3.4).
        Assert.Contains(
            "AddSubscriber(\"community\",ordered:false,\"Ai.ModerationScored.v1\",\"Ai.AiTaskFailed.v1\")",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "AddSubscriber(\"community\",ordered:false,\"Identity.AccountDeletionRequested.v1\")", compact, StringComparison.Ordinal);

        // And Identity's own subscription to Community's answer, which completes an account's deletion.
        Assert.Contains(
            "AddSubscriber(\"identity\",ordered:false,\"Community.AccountDataErased.v1\")", compact, StringComparison.Ordinal);
    }
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>
    /// One conflict no retry cures: an item that has already been decided. An item is judged once per time it is
    /// queued, and the decision in force is answered by reading it — not by trying again.
    /// </summary>
    public static readonly string[] ReviewedStateConflicts = [CommunityErrorCodes.AlreadyDecided];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(CommunityErrorCodes).Assembly, ReviewedStateConflicts));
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
