using System.Text.Json;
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

/// <summary>
/// The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>: one, the taxonomy term Recipes
/// projects (RP.1.6), with its survivor and its hub's copy since RP.4.5. <c>IngredientChanged</c> and <c>IngredientsMerged</c> arrive with their first subscriber (PC-60).
/// </summary>
public class EventContractTests
{
    [Fact]
    public void The_published_events_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(
            typeof(CatalogService).Assembly,
            CatalogDomain.ServiceName,

            // What an ingredient is made from and which diets it suits: platform reference data about a food, with no
            // account, household or person in it — not a member's diets and allergens, which never leave Identity and
            // Household (RP.1.9, rp-1-9-diet-allergen-tags.md).
            reviewedReferenceFields: ["Catalog.IngredientChanged.v1.Allergens", "Catalog.IngredientChanged.v1.Diets"]));

    [Fact]
    public void Every_event_it_publishes_has_a_topic_with_a_subscriber()
    {
        // The emulator refuses a topic with no subscription (PC-18), so an event and its subscriber move together:
        // Catalog's are Recipes' projections of the taxonomy (RP.1.6) and of the ingredients (RP.1.8, PC-141), and
        // its answer to an account's deletion, which Identity alone reads (RP.3.1, PC-53).
        var declared = JsonSerializer.Deserialize<JsonElement>(
            File.ReadAllText(EventContract.SnapshotPath(SourcePath(), "events-v1.json")));

        var events = declared.EnumerateArray()
            .Where(message => message.GetProperty("kind").GetString() == "event")
            .Select(message => message.GetProperty("eventType").GetString())
            .ToList();

        Assert.Equal(
            ["Catalog.AccountDataErased.v1", "Catalog.IngredientChanged.v1", "Catalog.TaxonomyTermChanged.v1"],
            events.Order(StringComparer.Ordinal));

        var appHost = string.Join(
            '\n',
            File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "AppHost", "PantryCooks.AppHost", "AppHost.cs"))
                .Split('\n')
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        var compact = string.Concat(appHost.Where(character => !char.IsWhiteSpace(character)));
        const string Opening = "AddEventTopic(\"catalog\",firstSubscriber:\"recipes\",ordered:false,";
        var start = compact.IndexOf(Opening, StringComparison.Ordinal);
        Assert.True(start >= 0, "Catalog's topic is declared with Recipes as its first subscriber.");

        // The topic's declaration and every subscription on it: an event reaches a consumer through either, and a
        // consumer that may not see Catalog's reference data gets its own subscription filtered to what it handles.
        var topology = compact[start..compact.IndexOf(");", start, StringComparison.Ordinal)]
            + string.Concat(Subscriptions(compact, "catalogEvents.AddSubscriber("));

        Assert.All(events, eventType => Assert.Contains($"\"{eventType}\"", topology, StringComparison.Ordinal));
    }

    /// <summary>Every <c>AddSubscriber</c> call on one topic, from the AppHost with its whitespace taken out.</summary>
    private static IEnumerable<string> Subscriptions(string compact, string opening)
    {
        for (var at = compact.IndexOf(opening, StringComparison.Ordinal); at >= 0;
            at = compact.IndexOf(opening, at + opening.Length, StringComparison.Ordinal))
        {
            yield return compact[at..compact.IndexOf(");", at, StringComparison.Ordinal)];
        }
    }

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(SourcePath())!);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PantryCooks.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>
    /// Conflicts no retry cures, reviewed one by one: a key or a word another ingredient already has, an ingredient
    /// that has been merged away, and two ingredients that disagree about an allergen or a diet (RP.1.9) — and, for a
    /// taxonomy term (RP.4.5), a key its facet has used, a name another offered term has, and a term merged away. Each
    /// needs an editor to change something, not a second attempt.
    /// </summary>
    public static readonly string[] ReviewedStateConflicts =
    [
        CatalogErrorCodes.KeyTaken,
        CatalogErrorCodes.TermTaken,
        CatalogErrorCodes.Merged,
        CatalogErrorCodes.MergeAllergenConflict,
        CatalogErrorCodes.MergeDietConflict,
        CatalogErrorCodes.TermKeyTaken,
        CatalogErrorCodes.TermNameTaken,
        CatalogErrorCodes.TermMerged,
    ];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(CatalogErrorCodes).Assembly, ReviewedStateConflicts));
}
