using System.Text.Json;
using System.Text.Json.Serialization;
using PantryCooks.Ai.Domain.Managers.Guardrails;
using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// An output document standing in for a capability's own, so the structured-output seam and the guardrails can be
/// exercised end to end.
/// </summary>
/// <remarks>
/// RP.3.3 defines no document type, because it defines no capability: the first capability defines the first triad —
/// document, exported schema, validator — and the seam is what RP.3.3 ships. This is that triad, in the test
/// assembly, written exactly as a capability's would be so the pattern the next prompt copies is a working one.
/// </remarks>
/// <param name="SchemaVersion">Pinned by the envelope to the template's own version.</param>
/// <param name="Answer">What the model said.</param>
/// <param name="Warnings">What it wants the cook to look at.</param>
public sealed record TestOutputDocument(
    [property: JsonPropertyName("schemaVersion")] string SchemaVersion,
    [property: JsonPropertyName("answer")] string Answer,
    [property: JsonPropertyName("warnings")] IReadOnlyList<TestOutputWarning> Warnings);

/// <param name="Kind">One of <see cref="AiWarningKind"/>, as a lower-case word.</param>
/// <param name="Text">The sentence a cook reads.</param>
public sealed record TestOutputWarning(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("text")] string Text);

/// <summary>
/// Holds a model's answer to <see cref="TestOutputDocument"/> and to the guardrails every capability uses.
/// </summary>
/// <remarks>
/// <b>Reject, never repair.</b> A mis-shaped, over-long or claim-carrying answer fails; it is never patched into
/// something the cook never reviewed and the model never said. The order of the stages is the point: shape, then
/// version, then the claim scan — a claim in a document that does not parse is not the finding worth reporting.
/// </remarks>
public static class TestOutputValidator
{
    /// <summary>The most characters an answer may be, so a runaway reply is refused rather than stored.</summary>
    public const int AnswerMaxLength = 2_000;

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    /// <summary>The delegate the gateway is given.</summary>
    public static AiOutputValidationOutcome<TestOutputDocument> Validate(string? payload, string expectedSchemaVersion)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return Failed(AiFailureCategory.OutputSchemaInvalid, AiOutputReason.EmptyPayload, "the reply was empty");
        }

        if (payload.Length > AnswerMaxLength * 4)
        {
            return Failed(
                AiFailureCategory.OutputSchemaInvalid, AiOutputReason.PayloadTooLarge, "the reply was far too long");
        }

        TestOutputDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<TestOutputDocument>(payload, Strict);
        }
        catch (JsonException)
        {
            // The provider's own text never travels: a message quoting it would put model output in a log.
            return Failed(
                AiFailureCategory.OutputSchemaInvalid,
                AiOutputReason.MalformedJson,
                "the reply was not one JSON document matching the schema");
        }

        if (document is null)
        {
            return Failed(AiFailureCategory.OutputSchemaInvalid, AiOutputReason.EmptyPayload, "the reply was null");
        }

        if (!string.Equals(document.SchemaVersion, expectedSchemaVersion, StringComparison.Ordinal))
        {
            return Failed(
                AiFailureCategory.OutputSchemaInvalid,
                AiOutputReason.SchemaVersionMismatch,
                $"the reply declared a schema version this capability does not accept; it must be "
                + $"'{expectedSchemaVersion}'");
        }

        if (document.Answer.Length > AnswerMaxLength)
        {
            return Failed(
                AiFailureCategory.OutputSchemaInvalid,
                AiOutputReason.ValueTooLong,
                $"the answer is longer than {AnswerMaxLength} characters");
        }

        // The guardrail every capability runs over every piece of free text it is about to keep (AI-09).
        if (AiClaimScanner.FirstAssurance(document.Answer) is { } claim)
        {
            return AiOutputValidationOutcome<TestOutputDocument>.Failed(
                AiClaimScanner.Refusal(claim, "the answer"));
        }

        foreach (var warning in document.Warnings)
        {
            // A warning may name an absence — "it cannot be made nut-free" is the honest limitation — but may never
            // assure anybody of anything.
            if (AiClaimScanner.FirstHardAssurance(warning.Text) is { } assurance)
            {
                return AiOutputValidationOutcome<TestOutputDocument>.Failed(
                    AiClaimScanner.Refusal(assurance, "a warning"));
            }
        }

        return AiOutputValidationOutcome<TestOutputDocument>.Success(document);
    }

    /// <summary>The warnings an answer carried, as the safety guardrail reads them.</summary>
    public static IReadOnlyList<AiSafetyWarning> WarningsOf(TestOutputDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return [.. document.Warnings.Select(warning => new AiSafetyWarning(
            Enum.TryParse<AiWarningKind>(warning.Kind, ignoreCase: true, out var kind) ? kind : AiWarningKind.Unspecified,
            warning.Text))];
    }

    private static AiOutputValidationOutcome<TestOutputDocument> Failed(
        AiFailureCategory category, string reasonCode, string message) =>
        AiOutputValidationOutcome<TestOutputDocument>.Failed(
            new AiOutputFailure(category, reasonCode, message, IsCorrectableByReprompt: true));
}
