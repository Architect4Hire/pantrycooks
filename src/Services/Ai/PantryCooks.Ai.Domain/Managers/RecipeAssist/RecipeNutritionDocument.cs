using System.Text.Json;
using System.Text.Json.Serialization;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Domain.Managers.RecipeAssist;

/// <summary>
/// What a model answers when it has estimated each ingredient line of a draft (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Per line, and there is no field for a total.</b> No total, no per-serving figure, no percentage of anything,
/// and nothing about whether the dish suits anybody. Recipes adds the known lines up and divides by the author's
/// serving count, because scaling and totals are deterministic domain code and never a model's
/// (<c>.claude/rules/ai.md</c>). A schema with nowhere to put a total cannot carry one.
/// </para>
/// <para>
/// <b><see cref="RecipeNutritionDocumentLine.Known"/> is why there is no nullable figure here.</b> An omitted
/// <c>kcal</c> would deserialize to 0 and validate — a model that forgot the field would have answered "this line
/// contributes nothing", which is a different fact from "I could not read this line" and the exact shape of the bug
/// PC-302 names. So every figure is required, every figure is a whole number, and a line the model could not read
/// says so and carries zeroes that mean nothing rather than nought.
/// </para>
/// <para>
/// Four nutrients and no more: energy and the three macronutrients. Sodium, fibre and the rest wait for the real
/// source RP.10.11 chooses — an estimate of a micronutrient from a model is a figure nobody should act on, and this
/// one has no public surface at all.
/// </para>
/// </remarks>
/// <param name="SchemaVersion">Pinned to <c>recipe.nutrition.v1</c>.</param>
/// <param name="Lines">One entry per line the prompt showed, by the number it was shown under.</param>
public sealed record RecipeNutritionDocument(
    [property: JsonPropertyName("schemaVersion"), JsonRequired] string SchemaVersion,
    [property: JsonPropertyName("lines"), JsonRequired] IReadOnlyList<RecipeNutritionDocumentLine> Lines);

/// <summary>One line's estimate, or that the line could not be read.</summary>
/// <param name="Line">The line's number, as the prompt showed it, from 1.</param>
/// <param name="Known">
/// Whether the model could tell what the ingredient is and how much of it there is. False requires every figure to
/// be zero, so an unknown line cannot smuggle a figure past the page that shows it as missing.
/// </param>
/// <param name="Kcal">Energy in kilocalories for the amount the line states.</param>
/// <param name="ProteinGrams">Protein in grams.</param>
/// <param name="FatGrams">Fat in grams.</param>
/// <param name="CarbohydrateGrams">Carbohydrate in grams.</param>
public sealed record RecipeNutritionDocumentLine(
    [property: JsonPropertyName("line"), JsonRequired] int Line,
    [property: JsonPropertyName("known"), JsonRequired] bool Known,
    [property: JsonPropertyName("kcal"), JsonRequired] int Kcal,
    [property: JsonPropertyName("proteinGrams"), JsonRequired] int ProteinGrams,
    [property: JsonPropertyName("fatGrams"), JsonRequired] int FatGrams,
    [property: JsonPropertyName("carbohydrateGrams"), JsonRequired] int CarbohydrateGrams);

/// <summary>
/// Holds a model's answer to <see cref="RecipeNutritionDocument"/>.
/// </summary>
/// <remarks>
/// <b>Reject, never clamp.</b> A figure outside the scale is a model that did not understand the question, and a
/// clamped one would be a number on a cook's screen that nobody can account for. A negative figure, a line nobody
/// was shown, a line answered twice, or a figure beside <c>known: false</c> each fail the whole answer.
/// </remarks>
internal static class RecipeNutritionValidator
{
    /// <summary>The schema version the template declares.</summary>
    public const string SchemaVersion = "recipe.nutrition.v1";

    /// <summary>The most characters a reply may be: five numbers a line, generously.</summary>
    private const int MaxPayloadLength = 12_000;

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    /// <summary>A validator bound to the number of lines this run showed.</summary>
    public static AiOutputValidatorDelegate<RecipeNutritionDocument> Against(int lineCount) =>
        (payload, expectedSchemaVersion) => Validate(payload, expectedSchemaVersion, lineCount);

    private static AiOutputValidationOutcome<RecipeNutritionDocument> Validate(
        string? payload, string expectedSchemaVersion, int lineCount)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return Failed(AiOutputReason.EmptyPayload, "the reply was empty");
        }

        if (payload.Length > MaxPayloadLength)
        {
            return Failed(AiOutputReason.PayloadTooLarge, "the reply was far too long for five figures a line");
        }

        RecipeNutritionDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<RecipeNutritionDocument>(payload, Strict);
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

        var answered = new HashSet<int>();

        foreach (var line in document.Lines)
        {
            if (line.Line < 1 || line.Line > lineCount)
            {
                return Failed(
                    AiOutputReason.ShapeInvalid,
                    $"answer only about the lines you were shown, by their own numbers from 1 to {lineCount}");
            }

            if (!answered.Add(line.Line))
            {
                return Failed(AiOutputReason.ShapeInvalid, "answer about each line once");
            }

            if (!line.Known)
            {
                if (line.Kcal != 0 || line.ProteinGrams != 0 || line.FatGrams != 0 || line.CarbohydrateGrams != 0)
                {
                    // A line said to be unreadable but carrying figures is two answers to one question, and the page
                    // that shows it would have to choose which to believe.
                    return Failed(
                        AiOutputReason.ShapeInvalid,
                        "a line you could not read carries zero for every figure: say unknown or give the figures, "
                        + "never both");
                }

                continue;
            }

            if (line.Kcal < 0 || line.Kcal > RecipeAssistLimits.MaxKcalPerLine)
            {
                return Failed(
                    AiOutputReason.ShapeInvalid,
                    $"energy for one line is a whole number of kilocalories from 0 to "
                    + $"{RecipeAssistLimits.MaxKcalPerLine}");
            }

            if (OutOfRange(line.ProteinGrams) || OutOfRange(line.FatGrams) || OutOfRange(line.CarbohydrateGrams))
            {
                return Failed(
                    AiOutputReason.ShapeInvalid,
                    $"protein, fat and carbohydrate for one line are whole numbers of grams from 0 to "
                    + $"{RecipeAssistLimits.MaxGramsPerLine}");
            }
        }

        return AiOutputValidationOutcome<RecipeNutritionDocument>.Success(document);
    }

    private static bool OutOfRange(int grams) => grams < 0 || grams > RecipeAssistLimits.MaxGramsPerLine;

    private static AiOutputValidationOutcome<RecipeNutritionDocument> Failed(string reasonCode, string message) =>
        AiOutputValidationOutcome<RecipeNutritionDocument>.Failed(
            new AiOutputFailure(
                AiFailureCategory.OutputSchemaInvalid, reasonCode, message, IsCorrectableByReprompt: true));
}
