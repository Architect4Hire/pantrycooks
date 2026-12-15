using System.Text.Json;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Recipes.Api.Controllers;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain;
using PantryCooks.Recipes.Domain.Managers.DataRights;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Recipes",
            typeof(RecipesController).Assembly,
            typeof(RecipesDbContext).Assembly,
            typeof(RecipesService).Assembly));
}

/// <summary>Everything it stores is in <c>recipes</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<RecipesDbContext>());
}

/// <summary>
/// Every table is on the account-data list. Nothing in <c>recipes</c> holds account data yet — a recipe has no
/// author until RP.1.7 — so the first column that names an account fails this until the list and the deletion
/// workflow are changed in the same change (<c>.claude/rules/tenancy.md</c>).
/// </summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<RecipesDbContext>(RecipesAccountData.Tables));
}

/// <summary>The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>.</summary>
public class EventContractTests
{
    [Fact]
    public void The_published_events_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(
            typeof(RecipesService).Assembly,
            RecipesDomain.ServiceName,
            // A recipe's diet tags and allergen flags (RP.1.16, PC-196): what a food is made from and which diets it
            // suits is platform reference data, as Catalog's own answers are (PC-155) — a fact about a recipe, with no
            // account, household or person in it. Reviewed here, field by field, as the guard requires; the guard's
            // word-match cannot tell these from a member's own diets and allergens, which may never leave Identity
            // and Household (.claude/rules/tenancy.md), and every other field with those words is still refused.
            reviewedReferenceFields:
            [
                "Recipes.RecipeVersionPublished.v1.DietTags",
                "Recipes.RecipeVersionPublished.v1.AllergenTags",
            ]));

    [Fact]
    public void Every_event_it_publishes_has_a_topic_with_a_subscriber()
    {
        // The emulator refuses a topic with no subscription (PC-18), so an event and its first subscriber move
        // together. Recipes publishes five: its answer to an account's deletion (PC-101), which Identity reads;
        // RecipeVersionPublished, which Search indexes (RP.1.13); RecipeViewsRanked, the week's most-viewed recipes,
        // which Search's trending row is ranked on (RP.1.17, PC-202); RecipeHidden, which says a recipe has left the
        // public so Search drops its document (RP.3.2); and RecipeSubmitted, which is declared with the moderation
        // queue that consumes it and has no producer until the submission form (CM-01, PC-255).
        var declared = JsonSerializer.Deserialize<JsonElement>(
            SourceTree.Read("src/Services/Recipes/PantryCooks.Recipes.Tests/Api/Snapshots/events-v1.json"));

        var events = declared.EnumerateArray()
            .Where(message => message.GetProperty("kind").GetString() == "event")
            .Select(message => message.GetProperty("eventType").GetString())
            .ToList();

        Assert.Equal(
            [
                "Recipes.AccountDataErased.v1", "Recipes.RecipeHidden.v1", "Recipes.RecipeSubmitted.v1",
                "Recipes.RecipeVersionPublished.v1", "Recipes.RecipeViewsRanked.v1",
            ],
            events.Order(StringComparer.Ordinal));

        var appHost = string.Join(
            '\n',
            SourceTree.Read("src/AppHost/PantryCooks.AppHost/AppHost.cs")
                .Split('\n')
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        // The topic is declared, and with a subscriber: `AddEventTopic` takes one and cannot be called without. Each
        // event is on the filter of a subscriber that handles it. Whitespace aside, so a line break moves nothing.
        var compact = string.Concat(appHost.Where(character => !char.IsWhiteSpace(character)));
        Assert.Contains(
            "AddEventTopic(\"recipes\",firstSubscriber:\"identity\",ordered:false,\"Recipes.AccountDataErased.v1\")",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "AddSubscriber(\"search\",ordered:false,\"Recipes.RecipeVersionPublished.v1\",\"Recipes.RecipeHidden.v1\","
            + "\"Recipes.RecipeViewsRanked.v1\")",
            compact,
            StringComparison.Ordinal);

        // And the moderation queue, which takes a submitted recipe in (RP.3.2, AD-02) and keeps a copy of the
        // published recipes a rating is allowed against (CM-03, RP.3.7).
        Assert.Contains(
            "AddSubscriber(\"community\",ordered:false,\"Recipes.RecipeSubmitted.v1\",\"Recipes.RecipeVersionPublished.v1\","
            + "\"Recipes.RecipeHidden.v1\")",
            compact,
            StringComparison.Ordinal);
    }
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>
    /// The three conflicts no retry cures: a slug an editor has to answer by choosing another, a recipe in a state
    /// this route does not publish from, and a recipe-box folder name the account is already using (RP.1.19) —
    /// each answered by typing something else, not by asking again. The stale save, the stale note, the stale
    /// folder and the unfinished picture carry their own advice (<c>reread</c> and <c>later</c>), so they are not
    /// listed here.
    /// </summary>
    public static readonly string[] ReviewedStateConflicts =
    [
        RecipeErrorCodes.SlugTaken,
        RecipeErrorCodes.NotPublishable,
        RecipeBoxErrorCodes.FolderNameTaken,
    ];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(RecipeErrorCodes).Assembly, ReviewedStateConflicts));
}

/// <summary>
/// The gateway's route table names Recipes' routes, and they are the ones the service really serves
/// (<c>.claude/rules/gateway.md</c>, "Routing"). The platform tests hold the table's shape; this holds the
/// agreement between the table and this service.
/// </summary>
public class GatewayRouteOwnershipTests
{
    [Theory]
    [InlineData("/api/v1/recipes/{**catch-all}", "public-read")]
    [InlineData("/api/v1/admin/recipes/{**catch-all}", "account")]
    [InlineData("/api/v1/me/recipe-box/{**catch-all}", "account")]
    [InlineData("/api/v1/me/submissions/{**catch-all}", "account")]
    public void Recipes_routes_go_to_recipes_on_the_limit_they_belong_on(string path, string limit)
    {
        var routes = JsonSerializer.Deserialize<JsonElement>(
            SourceTree.Read("src/Gateway/PantryCooks.Gateway/appsettings.json"))
            .GetProperty("ReverseProxy").GetProperty("Routes");

        var route = routes.EnumerateObject()
            .Single(candidate => candidate.Value.GetProperty("Match").GetProperty("Path").GetString() == path).Value;

        Assert.Equal(RecipesService.Name, route.GetProperty("ClusterId").GetString());
        Assert.Equal(RecipesService.Name, route.GetProperty("Metadata").GetProperty("Service").GetString());
        Assert.Equal(limit, route.GetProperty("RateLimiterPolicy").GetString());
    }
}
