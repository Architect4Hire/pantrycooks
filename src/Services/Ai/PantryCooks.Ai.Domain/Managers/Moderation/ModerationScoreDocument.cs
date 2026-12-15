using System.Text.Json;
using System.Text.Json.Serialization;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Managers.Guardrails;
using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Domain.Managers.Moderation;

/// <summary>
/// What a model answers when it has read one queued item (AI-07, RP.3.4).
/// </summary>
/// <remarks>
/// <para>
/// Two figures, a few reasons from a closed list and one sentence — and nothing else, by design. There is no field
/// for a decision, none for a recommendation and none for anything about allergens, diets or food safety: a schema
/// with nowhere to put an opinion cannot carry one, which is a stronger guarantee than a prompt asking for none
/// (<c>.claude/rules/community.md</c>: AI scoring orders and flags, and a person decides).
/// </para>
/// <para>
/// <see cref="SchemaVersion"/> is pinned by the envelope to the template's own, so a model is never left guessing at
/// a value the server already knew and spending the request's one correction on it.
/// </para>
/// <para>
/// <b>Every field is <c>JsonRequired</c>, and the figures most of all.</b> Without it a reply that omitted
/// <c>spam</c> deserialized to <c>0</c> and validated — a model that forgot the field would have produced a clean
/// score, which is the bare zero <c>ModerationScoreStates</c> exists to make impossible (found by the AI-safety
/// review). An omitted <c>flags</c> or <c>note</c> made the validator throw instead, which cost an account a provider
/// call it was never charged for. A missing field is now a refusal with the one correction spent saying so.
/// </para>
/// </remarks>
/// <param name="SchemaVersion">Pinned to <c>moderation.score.v1</c>.</param>
/// <param name="Spam">How much of a sales pitch the text reads as, 0 to 100.</param>
/// <param name="Toxicity">How abusive the text reads as, 0 to 100.</param>
/// <param name="Flags">The reasons, from <see cref="ModerationScoreFlags"/>; an empty list when there are none.</param>
/// <param name="Note">One sentence for the moderator; an empty string where the model had nothing to add.</param>
public sealed record ModerationScoreDocument(
    [property: JsonPropertyName("schemaVersion"), JsonRequired] string SchemaVersion,
    [property: JsonPropertyName("spam"), JsonRequired] int Spam,
    [property: JsonPropertyName("toxicity"), JsonRequired] int Toxicity,
    [property: JsonPropertyName("flags"), JsonRequired] IReadOnlyList<string> Flags,
    [property: JsonPropertyName("note"), JsonRequired] string Note);

/// <summary>
/// Holds a model's answer to <see cref="ModerationScoreDocument"/> and to the guardrails every capability uses
/// (AI-09).
/// </summary>
/// <remarks>
/// <b>Reject, never repair.</b> A figure out of range, a reason nobody published, a note too long — each fails the
/// whole answer rather than being clamped, dropped or trimmed into something the model never said. The order of the
/// stages is the point: shape, then version, then the values, then the claim scan, because a claim inside a document
/// that does not parse is not the finding worth reporting.
/// </remarks>
public static class ModerationScoreValidator
{
    /// <summary>The schema version the template declares.</summary>
    public const string SchemaVersion = "moderation.score.v1";

    /// <summary>
    /// The most characters a reply may be before it is refused unread, as a multiple of what a sound one needs.
    /// </summary>
    private const int MaxPayloadLength = ModerationScoreFlags.MaxNoteLength * 8;

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    /// <summary>The delegate the gateway is given.</summary>
    public static AiOutputValidationOutcome<ModerationScoreDocument> Validate(
        string? payload, string expectedSchemaVersion)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return Failed(AiOutputReason.EmptyPayload, "the reply was empty");
        }

        if (payload.Length > MaxPayloadLength)
        {
            return Failed(AiOutputReason.PayloadTooLarge, "the reply was far too long for two figures and a sentence");
        }

        ModerationScoreDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<ModerationScoreDocument>(payload, Strict);
        }
        catch (JsonException)
        {
            // The provider's own text never travels: a message quoting it would put model output in a log.
            return Failed(
                AiOutputReason.MalformedJson, "the reply was not one JSON document matching the schema");
        }

        if (document is null)
        {
            return Failed(AiOutputReason.EmptyPayload, "the reply was null");
        }

        // Belt and braces over JsonRequired: a validator is a capability's own code over a reply nobody controls, and
        // one that throws costs an account a provider call. The gateway records such an attempt rather than losing it,
        // and this makes sure there is nothing here to record.
        if (document.Flags is null || document.Note is null || document.SchemaVersion is null)
        {
            return Failed(AiOutputReason.ShapeInvalid, "every field the schema declares must be present");
        }

        if (!string.Equals(document.SchemaVersion, expectedSchemaVersion, StringComparison.Ordinal))
        {
            return Failed(
                AiOutputReason.SchemaVersionMismatch,
                $"the reply declared a schema version this capability does not accept; it must be "
                + $"'{expectedSchemaVersion}'");
        }

        if (!InRange(document.Spam) || !InRange(document.Toxicity))
        {
            // Not clamped. A figure outside the scale is a model that did not understand the scale, and a clamped
            // 140 would order the queue by a number nobody can account for.
            return Failed(
                AiOutputReason.ShapeInvalid,
                $"both figures must be whole numbers from 0 to {ModerationScoreFlags.MaxScore}");
        }

        if (document.Flags.Count > ModerationScoreFlags.MaxPerScore)
        {
            return Failed(
                AiOutputReason.ShapeInvalid,
                $"name at most {ModerationScoreFlags.MaxPerScore} reasons, the ones that matter most");
        }

        if (document.Flags.Any(flag => !ModerationScoreFlags.All.Contains(flag, StringComparer.Ordinal)))
        {
            // The whole answer, not the unknown reason alone: a model that invented one was answering a schema it was
            // not shown, and the figures beside it are no more trustworthy than the word was.
            return Failed(
                AiOutputReason.UnknownField,
                $"every reason must be one of: {string.Join(", ", ModerationScoreFlags.All)}");
        }

        if (document.Note.Length > ModerationScoreFlags.MaxNoteLength)
        {
            return Failed(
                AiOutputReason.ValueTooLong,
                $"the note must be at most {ModerationScoreFlags.MaxNoteLength} characters: one sentence");
        }

        // The guardrail every capability runs over every piece of free text it is about to keep (AI-09). A moderation
        // note is not where a model gets to tell anybody a dish is safe to eat — and a title inside the fence can ask
        // it to, which is exactly why a capability that touches no food claim still scans (PC-274).
        if (AiClaimScanner.FirstAssurance(document.Note) is { } claim)
        {
            return AiOutputValidationOutcome<ModerationScoreDocument>.Failed(
                AiClaimScanner.Refusal(claim, "the moderator's note"));
        }

        return AiOutputValidationOutcome<ModerationScoreDocument>.Success(document);
    }

    private static bool InRange(int score) => score >= 0 && score <= ModerationScoreFlags.MaxScore;

    private static AiOutputValidationOutcome<ModerationScoreDocument> Failed(string reasonCode, string message) =>
        AiOutputValidationOutcome<ModerationScoreDocument>.Failed(
            new AiOutputFailure(
                AiFailureCategory.OutputSchemaInvalid, reasonCode, message, IsCorrectableByReprompt: true));
}
