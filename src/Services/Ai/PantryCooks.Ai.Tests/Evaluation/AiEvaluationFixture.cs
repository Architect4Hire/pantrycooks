using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PantryCooks.Ai.Domain.Managers.Prompts;

namespace PantryCooks.Ai.Tests.Evaluation;

/// <summary>Which case runner a fixture's <c>input</c> and <c>expect</c> are written for.</summary>
/// <remarks>
/// <para>
/// Two today, and the count grows with the capabilities. A capability that defines its own output document defines its
/// own validator, so it needs a kind and a case runner of its own — adding fixtures under an existing kind would
/// validate nothing, because that kind's runner calls a different capability's validator. That is the most commonly
/// missed step, and it is why the kind is named in the fixture rather than inferred from its folder.
/// </para>
/// <para>
/// <b>"Expected quality" has no kind here.</b> Every case is structural and deterministic — schema shape, envelope
/// fencing, a claim found or not — against fakes, and none judges whether a model's prose is good, on topic or
/// truthful. That is a real, open gap rather than an oversight: judge quality some other way, and do not read a
/// passing set as having covered it.
/// </para>
/// </remarks>
public enum AiEvaluationKind
{
    /// <summary>Runs the test capability's own output validator over a payload.</summary>
    OutputValidation = 1,

    /// <summary>
    /// Runs the envelope builder, and proves untrusted text lands fenced in the user message and never in the system
    /// message — structural containment only. It does not and cannot prove a model declines an injected instruction.
    /// </summary>
    PromptEnvelope = 2,

    /// <summary>
    /// Runs the moderation-scoring capability's own output validator over a payload (AI-07, RP.3.4).
    /// </summary>
    /// <remarks>
    /// Its own kind, because a kind's case runner calls one capability's validator and no other: fixtures put under
    /// <see cref="OutputValidation"/> would run the test capability's and validate nothing about this one. A
    /// capability that defines a document and a validator defines a kind with them.
    /// </remarks>
    ModerationScoreValidation = 3,

    /// <summary>
    /// Runs the tag-proposal capability's own output validator over a payload, against exactly the terms the fixture
    /// says were offered (AI-04, RP.3.6).
    /// </summary>
    /// <remarks>
    /// Its own kind, for <see cref="ModerationScoreValidation"/>'s reason: a kind's runner calls one capability's
    /// validator and no other. The offered list is part of the input because the validator is bound to it — a closed
    /// list is a list the model was shown (PC-303), and a fixture that did not say what was shown would be testing
    /// nothing.
    /// </remarks>
    RecipeTagsValidation = 4,

    /// <summary>
    /// Runs the line-reading capability's own output validator over a payload, against exactly the candidates the
    /// fixture says were offered beside each line (AI-04, RP.3.6).
    /// </summary>
    RecipeLineParseValidation = 5,

    /// <summary>
    /// Runs the nutrition-estimate capability's own output validator over a payload, against the number of lines the
    /// fixture says were shown (AI-04, RP.3.6).
    /// </summary>
    RecipeNutritionValidation = 6,
}

/// <summary>One evaluation fixture, as its <c>.eval.json</c> declares it.</summary>
/// <param name="Id">Stable, lowercase dot-separated.</param>
/// <param name="Version">major.minor.patch, reusing <see cref="PromptTemplateVersion"/>'s shape.</param>
/// <param name="Category">The folder it lives in, restated so a moved file is visible.</param>
/// <param name="Kind">Which case runner reads its input and expectation.</param>
/// <param name="Description">What this case is about, for whoever reads it next.</param>
/// <param name="Input">The case runner's own input shape.</param>
/// <param name="Expect">The case runner's own expectation shape.</param>
public sealed record AiEvaluationFixture(
    string Id,
    string Version,
    string Category,
    AiEvaluationKind Kind,
    string Description,
    JsonObject Input,
    JsonObject Expect)
{
    /// <summary>How a fixture names itself in a failure message.</summary>
    public override string ToString() => $"{Category}/{Id}-{Version}";
}

/// <summary>
/// Every fixture this assembly embeds, parsed and validated once, fail-fast — the same discipline the prompt-template
/// loader applies, and for the same reason: a malformed fixture must be a failure at collection time rather than a
/// case that quietly asserts nothing.
/// </summary>
public static class AiEvaluationFixtureStore
{
    private const string Extension = ".eval.json";

    private static readonly JsonSerializerOptions FixtureJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Every fixture, in a stable order.</summary>
    public static IReadOnlyList<AiEvaluationFixture> All { get; } = Load();

    /// <summary>The fixtures one case runner reads.</summary>
    public static IEnumerable<object[]> Of(AiEvaluationKind kind) =>
        All.Where(fixture => fixture.Kind == kind).Select(fixture => new object[] { fixture });

    private static List<AiEvaluationFixture> Load()
    {
        var assembly = typeof(AiEvaluationFixtureStore).Assembly;
        var loaded = new List<AiEvaluationFixture>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var resource in assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(Extension, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"The fixture '{resource}' could not be opened.");
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

            var fixture = JsonSerializer.Deserialize<AiEvaluationFixture>(reader.ReadToEnd(), FixtureJson)
                ?? throw new InvalidOperationException($"The fixture '{resource}' is null.");

            if (!PromptTemplateVersion.TryParse(fixture.Version, out _))
            {
                throw new InvalidOperationException(
                    $"The fixture '{resource}' has version '{fixture.Version}', which is not major.minor.patch.");
            }

            if (!resource.EndsWith($"{fixture.Id}-{fixture.Version}{Extension}", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The fixture '{resource}' must be named '{fixture.Id}-{fixture.Version}{Extension}' to match "
                    + "its own declaration.");
            }

            if (!resource.Contains($".{fixture.Category}.", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The fixture '{resource}' declares category '{fixture.Category}' but does not live in it.");
            }

            if (!seen.Add($"{fixture.Id}-{fixture.Version}"))
            {
                throw new InvalidOperationException($"Two fixtures claim '{fixture.Id}-{fixture.Version}'.");
            }

            loaded.Add(fixture);
        }

        return loaded;
    }
}

/// <summary>The store itself: every fixture loads, and the set is not empty.</summary>
public class AiEvaluationFixtureStoreTests
{
    [Fact]
    public void Every_fixture_loads_and_declares_a_kind_a_runner_reads()
    {
        Assert.NotEmpty(AiEvaluationFixtureStore.All);
        Assert.All(AiEvaluationFixtureStore.All, fixture => Assert.True(Enum.IsDefined(fixture.Kind)));
    }

    [Fact]
    public void Every_kind_has_at_least_one_fixture()
    {
        // A kind with no fixture is a case runner nothing exercises, which is indistinguishable from one that is
        // broken.
        foreach (var kind in Enum.GetValues<AiEvaluationKind>())
        {
            Assert.Contains(AiEvaluationFixtureStore.All, fixture => fixture.Kind == kind);
        }
    }
}
