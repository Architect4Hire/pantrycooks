using System.Text.Json;
using System.Text.Json.Serialization;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Ai.Domain.Managers.RecipeAssist;

/// <summary>
/// What a model answers when it has read the ingredient lines PantryCooks could not read with certainty (AI-04,
/// RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// One entry per line it was shown, each naming the candidate it chose or naming none. There is no field for an
/// amount, a unit or a preparation: reading a measure is arithmetic, and arithmetic is the deterministic parser's
/// (<c>.claude/rules/ai.md</c>). There is no field for a new ingredient, because a model may not add one to
/// Catalog's list. And there is nothing about allergens or diets, which PantryCooks works out itself from what the
/// ingredient is known to contain (RP.1.9).
/// </para>
/// <para>
/// <see cref="RecipeLineParseDocumentLine.Key"/> is an empty string for "none of these", rather than a missing or
/// null field: every field a document declares is required (PC-302), and an omitted key that deserialized to null
/// would have read as a deliberate "no ingredient" from a model that had simply forgotten to answer.
/// </para>
/// </remarks>
/// <param name="SchemaVersion">Pinned to <c>recipe.line-parse.v1</c>.</param>
/// <param name="Lines">One entry per line the prompt showed, by the number it was shown under.</param>
public sealed record RecipeLineParseDocument(
    [property: JsonPropertyName("schemaVersion"), JsonRequired] string SchemaVersion,
    [property: JsonPropertyName("lines"), JsonRequired] IReadOnlyList<RecipeLineParseDocumentLine> Lines);

/// <summary>One line's reading: the candidate chosen, or none.</summary>
/// <param name="Line">The line's number, as the prompt showed it, from 1.</param>
/// <param name="Key">The chosen candidate's key, or an empty string when none of them is the ingredient.</param>
public sealed record RecipeLineParseDocumentLine(
    [property: JsonPropertyName("line"), JsonRequired] int Line,
    [property: JsonPropertyName("key"), JsonRequired] string Key);

/// <summary>
/// Holds a model's answer to <see cref="RecipeLineParseDocument"/>, and to the candidates each line was shown.
/// </summary>
/// <remarks>
/// <b>Per line, not per answer.</b> A key is accepted only if it was a candidate for <em>that</em> line: a model that
/// reached across to the list beside another line has answered about the wrong ingredient, which on this capability
/// is the answer that becomes an allergen statement once a cook confirms it. The whole answer is refused, never the
/// one entry.
/// </remarks>
internal static class RecipeLineParseValidator
{
    /// <summary>The schema version the template declares.</summary>
    public const string SchemaVersion = "recipe.line-parse.v1";

    /// <summary>The most characters a reply may be: a number and a short key per line, generously.</summary>
    private const int MaxPayloadLength = 8_000;

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    /// <summary>A validator bound to the lines this run showed and the candidates it showed for each.</summary>
    /// <param name="lines">The lines, in the order they were numbered from 1.</param>
    public static AiOutputValidatorDelegate<RecipeLineParseDocument> Against(
        IReadOnlyList<RecipeAssistLineV1> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var candidatesByLine = lines
            .Select((line, index) => (Number: index + 1, Keys: new HashSet<string>(
                line.Candidates.Take(RecipeAssistLimits.MaxCandidatesPerLine).Select(candidate => candidate.Key),
                StringComparer.Ordinal)))
            .ToDictionary(pair => pair.Number, pair => pair.Keys);

        return (payload, expectedSchemaVersion) => Validate(payload, expectedSchemaVersion, candidatesByLine);
    }

    private static AiOutputValidationOutcome<RecipeLineParseDocument> Validate(
        string? payload, string expectedSchemaVersion, Dictionary<int, HashSet<string>> candidatesByLine)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return Failed(AiOutputReason.EmptyPayload, "the reply was empty");
        }

        if (payload.Length > MaxPayloadLength)
        {
            return Failed(
                AiOutputReason.PayloadTooLarge,
                "the reply was far too long for one ingredient key a line");
        }

        RecipeLineParseDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<RecipeLineParseDocument>(payload, Strict);
        }
        catch (JsonException)
        {
            return Failed(AiOutputReason.MalformedJson, "the reply was not one JSON document matching the schema");
        }

        if (document is null)
        {
            return Failed(AiOutputReason.EmptyPayload, "the reply was null");
        }

        if (document.SchemaVersion is null || document.Lines is null || document.Lines.Any(line => line is null))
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

        if (document.Lines.Any(line => line.Key is null))
        {
            return Failed(
                AiOutputReason.ShapeInvalid,
                "every line names a key, which is an empty string when none of its candidates is the ingredient");
        }

        var answered = new HashSet<int>();

        foreach (var line in document.Lines)
        {
            if (!candidatesByLine.TryGetValue(line.Line, out var candidates))
            {
                return Failed(
                    AiOutputReason.ShapeInvalid,
                    $"answer only about the lines you were shown, by their own numbers from 1 to "
                    + $"{candidatesByLine.Count}");
            }

            if (!answered.Add(line.Line))
            {
                return Failed(AiOutputReason.ShapeInvalid, "answer about each line once");
            }

            if (line.Key.Length > 0 && !candidates.Contains(line.Key))
            {
                // Including a key that was a candidate for a *different* line. On this capability that is an answer
                // about the wrong ingredient, which is the one that becomes a statement about an allergen once a
                // cook confirms it.
                return Failed(
                    AiOutputReason.UnknownField,
                    "every key must be one of the candidates listed beside that same line, spelled exactly as it was "
                    + "shown, or an empty string for none of them");
            }
        }

        return AiOutputValidationOutcome<RecipeLineParseDocument>.Success(document);
    }

    private static AiOutputValidationOutcome<RecipeLineParseDocument> Failed(string reasonCode, string message) =>
        AiOutputValidationOutcome<RecipeLineParseDocument>.Failed(
            new AiOutputFailure(
                AiFailureCategory.OutputSchemaInvalid, reasonCode, message, IsCorrectableByReprompt: true));
}
