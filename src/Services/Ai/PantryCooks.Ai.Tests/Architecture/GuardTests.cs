using System.Reflection;
using PantryCooks.Ai.Api.Controllers;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers;
using PantryCooks.Ai.Domain.Managers.DataRights;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.Ai.Tests.Support;
using PantryCooks.BuildingBlocks.Testing;

namespace PantryCooks.Ai.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Ai",
            typeof(AiAllowanceController).Assembly,
            typeof(AiDbContext).Assembly,
            typeof(AiService).Assembly));
}

/// <summary>Everything it stores is in <c>ai</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<AiDbContext>());
}

/// <summary>
/// Every table is on the account-data list. Unlike every service before it, all of what the AI service holds is one
/// account's own, and all of it is deleted with the account.
/// </summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<AiDbContext>(AiAccountData.Tables));
}

/// <summary>
/// The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>, and what it consumes is what the
/// AppHost subscribes it to, filter by filter.
/// </summary>
public class EventContractTests
{
    [Fact]
    public void The_messages_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(
            typeof(AiService).Assembly,
            AiDomain.ServiceName,

            // Which template answered, and which version of it — the identity of a prompt, never a word of its body.
            // That is the whole point of a template carrying a checksum: an answer stays explainable after the
            // template moves on, without a prompt ever being stored or sent anywhere (PC-271). The guard's "prompt"
            // fragment is there to stop a body travelling, and these two are what travels instead of one: Community
            // draws the provenance line under a score's generated label from them (AI-07, RP.3.4).
            reviewedReferenceFields:
            [
                "Ai.ModerationScored.v1.PromptTemplateId",
                "Ai.ModerationScored.v1.PromptTemplateVersion",

                // And the same two on each of the three submission-assist answers (AI-04, RP.3.6), for the same
                // reason: Recipes draws each proposal's provenance line under its generated label from them, and the
                // identity of a prompt is not a word of its body.
                "Ai.RecipeTagsProposed.v1.PromptTemplateId",
                "Ai.RecipeTagsProposed.v1.PromptTemplateVersion",
                "Ai.RecipeLineParsesProposed.v1.PromptTemplateId",
                "Ai.RecipeLineParsesProposed.v1.PromptTemplateVersion",
                "Ai.RecipeNutritionEstimated.v1.PromptTemplateId",
                "Ai.RecipeNutritionEstimated.v1.PromptTemplateVersion",
            ]));

    [Fact]
    public void Its_subscriptions_are_declared_in_the_app_host()
    {
        var compact = string.Concat(Repository.AppHostWithoutComments().Where(character => !char.IsWhiteSpace(character)));

        // Its own topic, declared with Identity as its first subscriber: everything the `ai` schema holds is one
        // account's own, so the deletion's answer is the first thing anybody reads from this topic.
        Assert.Contains(
            "AddEventTopic(\"ai\",firstSubscriber:\"identity\",ordered:false,\"Ai.AccountDataErased.v1\")",
            compact,
            StringComparison.Ordinal);

        // And Community reads its first capability's answer, and the failure that says there isn't one (AI-07,
        // RP.3.4). Ai.AiTaskCompleted still has no subscriber: a score travels on its own event, which says what the
        // work found where the lifecycle event says only that it finished (PC-18).
        Assert.Contains(
            "AddSubscriber(\"community\",ordered:false,\"Ai.ModerationScored.v1\",\"Ai.AiTaskFailed.v1\")",
            compact,
            StringComparison.Ordinal);

        // And Recipes reads the three submission-assist answers and the failure that says there is none (AI-04,
        // RP.3.6). Its own subscription, filtered to its own three, so a moderation score is not delivered to it.
        Assert.Contains(
            "AddSubscriber(\"recipes\",ordered:false,\"Ai.RecipeTagsProposed.v1\",\"Ai.RecipeLineParsesProposed.v1\","
            + "\"Ai.RecipeNutritionEstimated.v1\",\"Ai.AiTaskFailed.v1\")",
            compact,
            StringComparison.Ordinal);

        // Its own subscription on Identity's topic, filtered to the one event it handles.
        Assert.Contains(
            "AddSubscriber(\"ai\",ordered:false,\"Identity.AccountDeletionRequested.v1\")",
            compact,
            StringComparison.Ordinal);

        // And the queue its work arrives on, declared with the other command queues.
        Assert.Contains("\"ai-requests\",", compact, StringComparison.Ordinal);
    }
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>
    /// None. The AI service's one conflict — two runs reaching for a period at the same instant — is cured by the
    /// same request, and says so with <c>ProblemRetry.Same</c>; nothing about the record changed, so there is nothing
    /// to re-read and nothing a reviewer has to take on trust.
    /// </summary>
    public static readonly string[] ReviewedStateConflicts = [];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(AiErrorCodes).Assembly, ReviewedStateConflicts));
}

/// <summary>
/// The AI boundary (<c>.claude/rules/ai.md</c>): only one assembly may name a provider SDK, and only the gateway may
/// call a model.
/// </summary>
public class AiBoundaryTests
{
    /// <summary>
    /// Every assembly a provider SDK may be referenced from. One.
    /// </summary>
    /// <remarks>
    /// The rule is a sentence in <c>.claude/rules/ai.md</c> — "Only <c>PantryCooks.Ai.Provider</c> names a provider
    /// SDK" — and this is what makes it a build failure instead of a review note. The named packages are the ones a
    /// model is actually reached through; a new provider is added here in the change that adds it, which is the point
    /// at which somebody decides whether it belongs in that assembly.
    /// </remarks>
    private static readonly string[] ProviderPackages = ["OpenAI", "Azure.AI.Inference", "Azure.AI.OpenAI"];

    [Fact]
    public void Only_the_provider_assembly_names_a_provider_sdk()
    {
        var offenders = new List<string>();

        foreach (var assembly in new[]
        {
            typeof(AiDbContext).Assembly,
            typeof(AiService).Assembly,
            typeof(AiAllowanceController).Assembly,
        })
        {
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (Array.Exists(ProviderPackages, package =>
                    string.Equals(reference.Name, package, StringComparison.OrdinalIgnoreCase)))
                {
                    offenders.Add($"{assembly.GetName().Name} references {reference.Name}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void Only_the_gateway_calls_a_model()
    {
        // IChatClient is injected into exactly one type in the domain. A capability that took one would be reaching a
        // provider with no hold taken and no attempt recorded, which is what the gateway exists to prevent.
        var takers = typeof(AiDbContext).Assembly.GetTypes()
            .Where(type => type.GetConstructors(BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic)
                .Any(constructor => constructor.GetParameters()
                    .Any(parameter => parameter.ParameterType == typeof(Microsoft.Extensions.AI.IChatClient))))
            .Select(type => type.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal([nameof(AiCompletionGateway)], takers);
    }

    [Fact]
    public void Nothing_in_the_schema_can_hold_a_prompt_or_an_answer()
    {
        // No column anywhere in the `ai` schema is wide enough, or named, to hold prompt or answer text
        // (.claude/rules/ai.md: prompt bodies and generated content are not logged by default — and a table with
        // nowhere to put them cannot accumulate them).
        var forbidden = new[] { "Prompt", "Answer", "Response", "Completion", "Payload", "Body", "Content", "Text" };

        var offenders = new List<string>();

        foreach (var property in typeof(AiDbContext).Assembly.GetTypes()
            .Where(type => type.Namespace?.Contains(".Managers.", StringComparison.Ordinal) == true)
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => (Type: type, Property: property))))
        {
            // PromptTemplateId, PromptTemplateVersion and PromptBodyChecksum name a prompt without reproducing one,
            // which is the whole reason a template carries a checksum.
            if (property.Property.Name.EndsWith("Checksum", StringComparison.Ordinal)
                || property.Property.Name.EndsWith("TemplateId", StringComparison.Ordinal)
                || property.Property.Name.EndsWith("TemplateVersion", StringComparison.Ordinal))
            {
                continue;
            }

            if (Array.Exists(forbidden, word =>
                    property.Property.Name.Contains(word, StringComparison.Ordinal))
                && property.Property.PropertyType == typeof(string)
                && IsEntity(property.Type))
            {
                offenders.Add($"{property.Type.Name}.{property.Property.Name}");
            }
        }

        Assert.Empty(offenders);
    }

    /// <summary>Whether this type is one the context maps, rather than a model or an options class.</summary>
    private static bool IsEntity(Type type) =>
        type.Name is "AiTask" or "AiCallRecord" or "AiHold" or "AiAllowance" or "AiAllowancePeriod";
}

/// <summary>
/// What this build's hosts actually ship in their <c>appsettings.json</c> (RP.3.4).
/// </summary>
/// <remarks>
/// A capability's per-call estimate and output ceiling live in configuration and nowhere else
/// (<c>.claude/rules/ai.md</c>, "Metering"). Two hosts read that configuration and only one of them runs tasks, so a
/// figure changed in the Api's file and forgotten in the Worker's would read as the policy on a dashboard and be a
/// different policy in fact.
/// </remarks>
public class ShippedSettingsTests
{
    [Fact]
    public void The_api_and_the_worker_ship_the_same_ai_settings() =>
        Assert.Equal(
            ShippedAiSettings.Api.ToJsonString(),
            ShippedAiSettings.Worker.ToJsonString());

    [Fact]
    public void Every_capability_this_build_offers_has_its_own_estimate_and_its_own_ceiling()
    {
        var catalog = new AiTaskCatalog();
        AiDomain.Capabilities(catalog);

        foreach (var kind in catalog.All.Select(descriptor => descriptor.Kind))
        {
            // Declared for the kind, not inherited from the platform default: a default estimate is what an unpriced
            // capability falls back to, and a capability that fell back to it would be metered as though it cost what
            // an adaptation costs.
            Assert.NotNull(ShippedAiSettings.Worker["Quota"]?["TaskEstimates"]?[kind]);
            Assert.NotNull(ShippedAiSettings.Worker["Gateway"]?["MaxOutputTokensByKind"]?[kind]);

            Assert.True(ShippedAiSettings.EstimateFor(kind) > 0m);
            Assert.True(ShippedAiSettings.CeilingFor(kind) > 0);
        }
    }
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
