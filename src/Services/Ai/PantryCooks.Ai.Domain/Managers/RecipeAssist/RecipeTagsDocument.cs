using System.Text.Json;
using System.Text.Json.Serialization;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Ai.Domain.Managers.RecipeAssist;

/// <summary>
/// What a model answers when it has read a draft and chosen the shelves it would be browsed by (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// A facet, a key, and nothing else — by design. There is no field for a reason, a confidence, a new term, or
/// anything about allergens, diets, nutrition or food safety. A schema with nowhere to put an opinion cannot carry
/// one, which is a stronger guarantee than a prompt asking for none, and a main ingredient is a shelf rather than a
/// statement about the food (<c>.claude/rules/recipes.md</c>).
/// </para>
/// <para>
/// No free prose at all, which is what keeps <c>AiClaimScanner</c> out of this validator: there is no sentence here
/// for an assurance to hide in. The keys are held to the list the model was shown, and that is the whole check.
/// </para>
/// <para>
/// <b>Every field is <c>JsonRequired</c></b> (PC-302): an omitted <c>terms</c> would deserialize to null and a
/// validator that then threw would cost an account a provider call it was never charged for.
/// </para>
/// </remarks>
/// <param name="SchemaVersion">Pinned to <c>recipe.tags.v1</c>.</param>
/// <param name="Terms">The terms chosen; an empty list when the model would choose none.</param>
public sealed record RecipeTagsDocument(
    [property: JsonPropertyName("schemaVersion"), JsonRequired] string SchemaVersion,
    [property: JsonPropertyName("terms"), JsonRequired] IReadOnlyList<RecipeTagsDocumentTerm> Terms);

/// <summary>One term a model chose, by the facet and key it was shown.</summary>
/// <param name="Facet">One of the facets the prompt offered.</param>
/// <param name="Key">A key from that facet's own offered list, spelled exactly as it was shown.</param>
public sealed record RecipeTagsDocumentTerm(
    [property: JsonPropertyName("facet"), JsonRequired] string Facet,
    [property: JsonPropertyName("key"), JsonRequired] string Key);

/// <summary>
/// Holds a model's answer to <see cref="RecipeTagsDocument"/>, and to the list it was actually shown.
/// </summary>
/// <remarks>
/// <b>Reject, never repair.</b> A key nobody offered, a facet nobody named, the same key twice, more than the bound
/// to one facet — each fails the whole answer rather than being dropped. A model that invented a term was answering a
/// list it was not shown, and the keys beside the invented one are no more trustworthy than it was.
/// </remarks>
internal static class RecipeTagsValidator
{
    /// <summary>The schema version the template declares.</summary>
    public const string SchemaVersion = "recipe.tags.v1";

    /// <summary>
    /// The most characters a reply may be before it is refused unread: every facet filled to the bound, generously.
    /// </summary>
    private const int MaxPayloadLength = 4_000;

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    /// <summary>
    /// A validator bound to the terms this run offered, which is what the gateway is given.
    /// </summary>
    /// <param name="offered">
    /// Exactly the facet-and-key pairs the prompt showed. A key outside it is refused, which is only fair because
    /// the model was shown the list (PC-303).
    /// </param>
    public static AiOutputValidatorDelegate<RecipeTagsDocument> Against(IReadOnlyList<RecipeAssistTermV1> offered)
    {
        ArgumentNullException.ThrowIfNull(offered);

        var allowed = new HashSet<(string Facet, string Key)>(
            offered.Select(term => (term.Facet, term.Key)));

        return (payload, expectedSchemaVersion) => Validate(payload, expectedSchemaVersion, allowed);
    }

    private static AiOutputValidationOutcome<RecipeTagsDocument> Validate(
        string? payload, string expectedSchemaVersion, HashSet<(string Facet, string Key)> allowed)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return Failed(AiOutputReason.EmptyPayload, "the reply was empty");
        }

        if (payload.Length > MaxPayloadLength)
        {
            return Failed(
                AiOutputReason.PayloadTooLarge, "the reply was far too long for a short list of tags");
        }

        RecipeTagsDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<RecipeTagsDocument>(payload, Strict);
        }
        catch (JsonException)
        {
            // The provider's own text never travels: a message quoting it would put model output in a log.
            return Failed(AiOutputReason.MalformedJson, "the reply was not one JSON document matching the schema");
        }

        if (document is null)
        {
            return Failed(AiOutputReason.EmptyPayload, "the reply was null");
        }

        if (document.SchemaVersion is null || document.Terms is null || document.Terms.Any(term => term is null))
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

        if (document.Terms.Any(term => term.Facet is null || term.Key is null))
        {
            return Failed(AiOutputReason.ShapeInvalid, "every term names a facet and a key");
        }

        if (document.Terms.Count > allowed.Count)
        {
            return Failed(
                AiOutputReason.ShapeInvalid, "the reply named more terms than there are terms to name");
        }

        var seen = new HashSet<(string Facet, string Key)>();
        var perFacet = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var term in document.Terms)
        {
            if (!allowed.Contains((term.Facet, term.Key)))
            {
                // The whole answer, not the unknown key alone: a model that invented one, or that filed a key under
                // the wrong facet, was answering a list it was not shown, and the rest of its choices are no more
                // trustworthy than that one was.
                return Failed(
                    AiOutputReason.UnknownField,
                    "every tag must be one of the keys offered for its own facet, spelled exactly as it was shown");
            }

            if (!seen.Add((term.Facet, term.Key)))
            {
                return Failed(AiOutputReason.ShapeInvalid, "name each tag once");
            }

            perFacet[term.Facet] = perFacet.GetValueOrDefault(term.Facet) + 1;

            if (perFacet[term.Facet] > RecipeAssistLimits.MaxTermsPerFacet)
            {
                return Failed(
                    AiOutputReason.ShapeInvalid,
                    $"name at most {RecipeAssistLimits.MaxTermsPerFacet} tags for one facet, the ones that matter "
                    + "most");
            }
        }

        return AiOutputValidationOutcome<RecipeTagsDocument>.Success(document);
    }

    private static AiOutputValidationOutcome<RecipeTagsDocument> Failed(string reasonCode, string message) =>
        AiOutputValidationOutcome<RecipeTagsDocument>.Failed(
            new AiOutputFailure(
                AiFailureCategory.OutputSchemaInvalid, reasonCode, message, IsCorrectableByReprompt: true));
}
