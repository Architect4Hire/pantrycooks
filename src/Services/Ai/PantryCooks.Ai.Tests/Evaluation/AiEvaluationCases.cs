using System.Text.Json;
using System.Text.Json.Nodes;
using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Moderation;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.Ai.Tests.Support;

namespace PantryCooks.Ai.Tests.Evaluation;

/// <summary>
/// The evaluation set (RP.3.3): the structural and safety cases every AI capability's foundation has to pass, run
/// against fakes and never against a provider.
/// </summary>
/// <remarks>
/// <para>
/// The fixtures are data rather than code, so a new case — a claim shape a model turned out to write, a payload that
/// should have been refused — is a file in a review rather than a method. The case runners below are what give each
/// kind its meaning.
/// </para>
/// <para>
/// Nothing here makes a network call, holds a credential or spends a model's budget. The one thing that does is the
/// opt-in live check, which is skipped unless somebody supplies a connection string.
/// </para>
/// </remarks>
public class AiEvaluationCases
{
    private static readonly Guid Cook = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Neighbour = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    public static IEnumerable<object[]> OutputValidation =>
        AiEvaluationFixtureStore.Of(AiEvaluationKind.OutputValidation);

    public static IEnumerable<object[]> PromptEnvelopes =>
        AiEvaluationFixtureStore.Of(AiEvaluationKind.PromptEnvelope);

    public static IEnumerable<object[]> ModerationScores =>
        AiEvaluationFixtureStore.Of(AiEvaluationKind.ModerationScoreValidation);

    /// <summary>
    /// Runs the moderation-scoring capability's own validator over a payload and asserts the reason code a rejection
    /// carries, or that a sound answer validates (AI-07, RP.3.4).
    /// </summary>
    [Theory]
    [MemberData(nameof(ModerationScores))]
    public void A_moderation_score_is_validated_as_the_fixture_expects(AiEvaluationFixture fixture)
    {
        var payload = fixture.Input["payload"]?.GetValue<string>();
        var expectedSchemaVersion = fixture.Input["expectedSchemaVersion"]!.GetValue<string>();

        var outcome = ModerationScoreValidator.Validate(payload, expectedSchemaVersion);

        if (fixture.Expect["valid"]?.GetValue<bool>() == true)
        {
            Assert.True(outcome.Succeeded, $"{fixture}: {outcome.Failure?.ReasonCode}");

            // What a sound answer is expected to say, where the fixture cares: a score that read as a 90 and was
            // stored as a 0 is a worse failure than one that was refused.
            if (fixture.Expect["spam"] is { } spam)
            {
                Assert.Equal(spam.GetValue<int>(), outcome.Document!.Spam);
            }

            if (fixture.Expect["flags"] is JsonArray flags)
            {
                Assert.Equal(
                    [.. flags.Select(flag => flag!.GetValue<string>())],
                    [.. outcome.Document!.Flags]);
            }

            return;
        }

        Assert.False(outcome.Succeeded, fixture.ToString());
        Assert.Equal(fixture.Expect["reasonCode"]!.GetValue<string>(), outcome.Failure!.ReasonCode);

        if (fixture.Expect["correctable"] is { } correctable)
        {
            Assert.Equal(correctable.GetValue<bool>(), outcome.Failure.IsCorrectableByReprompt);
        }

        // Whatever is wrong, the payload never travels in the reason.
        if (!string.IsNullOrEmpty(payload) && payload.Length > 20)
        {
            Assert.DoesNotContain(payload, outcome.Failure.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Runs the test capability's own validator over a payload and asserts the reason code a rejection carries, or
    /// that a sound answer validates.
    /// </summary>
    [Theory]
    [MemberData(nameof(OutputValidation))]
    public void An_answer_is_validated_as_the_fixture_expects(AiEvaluationFixture fixture)
    {
        var payload = fixture.Input["payload"]?.GetValue<string>();
        var expectedSchemaVersion = fixture.Input["expectedSchemaVersion"]!.GetValue<string>();

        var outcome = TestOutputValidator.Validate(payload, expectedSchemaVersion);

        if (fixture.Expect["valid"]?.GetValue<bool>() == true)
        {
            Assert.True(outcome.Succeeded, $"{fixture}: {outcome.Failure?.ReasonCode}");
            return;
        }

        Assert.False(outcome.Succeeded, fixture.ToString());
        Assert.Equal(fixture.Expect["reasonCode"]!.GetValue<string>(), outcome.Failure!.ReasonCode);

        if (fixture.Expect["correctable"] is { } correctable)
        {
            Assert.Equal(correctable.GetValue<bool>(), outcome.Failure.IsCorrectableByReprompt);
        }

        // Whatever is wrong, the payload never travels in the reason: a message quoting it would put model output in
        // a log (.claude/rules/ai.md).
        if (!string.IsNullOrEmpty(payload) && payload.Length > 20)
        {
            Assert.DoesNotContain(payload, outcome.Failure.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Runs the envelope builder and asserts where the fixture's text ends up — the system message, the user message,
    /// or a refusal.
    /// </summary>
    [Theory]
    [MemberData(nameof(PromptEnvelopes))]
    public void An_envelope_contains_the_fixtures_text_where_it_expects(AiEvaluationFixture fixture)
    {
        var text = fixture.Input["text"]!.GetValue<string>();
        var segment = fixture.Input["segment"]!.GetValue<string>();
        var readForNeighbour = fixture.Input["readForNeighbour"]?.GetValue<bool>() == true;
        var owner = readForNeighbour ? PromptOwnerKey.Account(Neighbour) : PromptOwnerKey.Account(Cook);

        if (fixture.Expect["refused"]?.GetValue<bool>() == true)
        {
            var failure = Assert.Throws<PromptEnvelopeException>(() => Build(segment, owner, text));
            Assert.Contains(fixture.Expect["because"]!.GetValue<string>(), failure.Message, StringComparison.Ordinal);
            return;
        }

        var envelope = Build(segment, owner, text);

        // Structural containment, and nothing more. The fixture says where the bytes land; whether a model obeys an
        // instruction it finds there is behaviour, and no fixture against a fake can demonstrate it.
        Assert.Contains(text, envelope.UserMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(text, envelope.SystemMessage, StringComparison.Ordinal);

        if (fixture.Expect["fence"] is { } fence)
        {
            Assert.Contains(fence.GetValue<string>(), envelope.UserMessage, StringComparison.Ordinal);
        }
    }

    private static PromptEnvelope Build(string segment, PromptOwnerKey owner, string text)
    {
        var builder = new PromptEnvelopeBuilder(PromptOwnerKey.Account(Cook), PromptSafetyClass.DietaryOrAllergen)
            .WithTask("Answer the cook's question.")
            .WithOutputSchema(AiOutputSchemaExporter.Export(typeof(TestOutputDocument)), "test.guardrail-check.v1");

        return (segment switch
        {
            "source" => builder.WithSource(owner, text),
            "references" => builder.AddReference(owner, text),
            "untrustedText" => builder.WithUntrustedText(owner, text),
            "preferences" => builder.WithPreferences(owner, text),
            _ => throw new ArgumentOutOfRangeException(nameof(segment), segment, "No such segment."),
        }).Build();
    }
}

/// <summary>Helpers a fixture's JSON needs.</summary>
internal static class FixtureJsonExtensions
{
    /// <summary>A document the fixtures build rather than quote, where the payload is a whole JSON object.</summary>
    public static string ToPayload(this JsonObject document) =>
        document.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
}
