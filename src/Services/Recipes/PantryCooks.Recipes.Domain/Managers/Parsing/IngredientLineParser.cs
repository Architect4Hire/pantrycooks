using PantryCooks.Catalog.Contracts;

namespace PantryCooks.Recipes.Domain.Managers.Parsing;

/// <summary>One ingredient a word form means in the projection, and the state that ingredient is in.</summary>
/// <param name="IngredientId">Catalog's ingredient id.</param>
/// <param name="State">Its state; only an active ingredient's words mean it.</param>
public sealed record WordHit(Guid IngredientId, string State);

/// <summary>
/// A line's parse as it is stored (RP.1.8): the family schema's ingredient line, with how sure the parser was, why,
/// and which grammar made it. The line's own text is kept beside it and never rewritten from it.
/// </summary>
/// <param name="Status">One of <see cref="ParseStatuses"/>.</param>
/// <param name="Confidence">0–100 (<see cref="ParseReasons.Confidence"/>); 100 for a person's.</param>
/// <param name="Reasons">The codes of <see cref="ParseReasons"/> that lowered it; empty for a person's.</param>
/// <param name="Quantity">The amount, or null.</param>
/// <param name="UnitKey">Catalog's unit key, or null.</param>
/// <param name="UnitText">The author's word for the unit, or null.</param>
/// <param name="IngredientId">Catalog's canonical ingredient, or null when none is the item.</param>
/// <param name="Item">The ingredient as the author named it, or null.</param>
/// <param name="Preparation">The rest of what the author said about it, or null.</param>
/// <param name="Optional">Whether the author marked it optional.</param>
/// <param name="ParserVersion">The grammar that made it, or null for a person's.</param>
public sealed record LineParse(
    string Status,
    int Confidence,
    IReadOnlyList<string> Reasons,
    LineQuantity? Quantity,
    string? UnitKey,
    string? UnitText,
    Guid? IngredientId,
    string? Item,
    string? Preparation,
    bool Optional,
    string? ParserVersion)
{
    /// <summary>Whether two parses say the same thing about a line, reasons in order included.</summary>
    public bool SameReadingAs(LineParse other) =>
        other is not null
        && Status == other.Status
        && Confidence == other.Confidence
        && Reasons.SequenceEqual(other.Reasons, StringComparer.Ordinal)
        && Quantity == other.Quantity
        && UnitKey == other.UnitKey
        && UnitText == other.UnitText
        && IngredientId == other.IngredientId
        && Item == other.Item
        && Preparation == other.Preparation
        && Optional == other.Optional
        && ParserVersion == other.ParserVersion;
}

/// <summary>
/// The ingredient line parser (RP.1.8, RC-02): the grammar's reading, completed by looking the item up in the
/// projection of Catalog's ingredients, and scored. Deterministic — the same text and the same catalogue give the
/// same parse on every host — and never a model (AI-04's suggestions arrive later, as proposals).
/// </summary>
/// <remarks>
/// <para>
/// Matching follows Catalog's own lookup rules (RP.0.9, PC-57): an exact word, then the fixed English plural rules,
/// never a nearest match. The first candidate form that any ingredient has decides: when exactly one active
/// ingredient has it, that is the match; when a retired ingredient has it — its words stay reserved — or two
/// ingredients briefly share it while their events cross (PC-141), nothing matches and a person decides.
/// </para>
/// <para>
/// Two-step so a save looks every line's forms up in one query: <see cref="IngredientLineGrammar.Read"/> for each
/// line, one lookup of every form, then <see cref="Complete"/>.
/// </para>
/// </remarks>
public static class IngredientLineParser
{
    /// <summary>The parse of a reading, given what each of its forms means.</summary>
    public static LineParse Complete(LineReading reading, IReadOnlyDictionary<string, IReadOnlyList<WordHit>> hits)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(hits);

        var reasons = new List<string>(reading.Reasons);

        var (ingredientId, matchReasons) = FirstMatch(reading.Candidates, hits);
        reasons.AddRange(matchReasons);

        if (ingredientId is null && !reasons.Contains(ParseReasons.Heading) && !reasons.Contains(ParseReasons.OfConstruction))
        {
            reasons.Add(reading.HasAlternatives ? ParseReasons.Alternatives : ParseReasons.NoIngredient);
        }

        // The line's other phrases (PC-144): an alternative after "or" costs unless it is the matched ingredient by
        // another name, and a part after the comma costs when it is a different ingredient. Either may carry an
        // allergen the matched ingredient does not, and the structure would lose it.
        foreach (var other in reading.Others ?? [])
        {
            var (otherId, _) = FirstMatch(other.Candidates, hits);

            if (other.IsAlternative && (otherId is null || otherId != ingredientId))
            {
                reasons.Add(ParseReasons.AlternativeNoted);
            }
            else if (!other.IsAlternative && otherId is { } another && another != ingredientId)
            {
                reasons.Add(ParseReasons.AnotherIngredient);
            }
        }

        var distinctReasons = reasons.Distinct(StringComparer.Ordinal).ToList();
        var confidence = ParseReasons.Confidence(distinctReasons);

        return new LineParse(
            confidence >= ParseReasons.Threshold ? ParseStatuses.Parsed : ParseStatuses.NeedsReview,
            confidence,
            distinctReasons,
            reading.Quantity,
            reading.UnitKey,
            reading.UnitText,
            ingredientId,
            reading.Item,
            reading.Preparation,
            reading.Optional,
            ParseReasons.ParserVersion);
    }

    /// <summary>Every form any of <paramref name="readings"/> may be looked up by, its other phrases' too: what one query fetches.</summary>
    public static IReadOnlyCollection<string> FormsOf(IEnumerable<LineReading> readings) =>
        readings
            .SelectMany(reading => reading.Candidates.Concat((reading.Others ?? []).SelectMany(other => other.Candidates)))
            .Select(candidate => candidate.Form)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The first candidate form any ingredient has decides: exactly one active ingredient is the match, with the
    /// candidate's reasons; a retired one's reserved word, or one two ingredients share, is no match.
    /// </summary>
    private static (Guid? IngredientId, IReadOnlyList<string> Reasons) FirstMatch(
        IReadOnlyList<FormCandidate> candidates, IReadOnlyDictionary<string, IReadOnlyList<WordHit>> hits)
    {
        foreach (var candidate in candidates)
        {
            if (!hits.TryGetValue(candidate.Form, out var found) || found.Count == 0)
            {
                continue;
            }

            var distinct = found.DistinctBy(hit => hit.IngredientId).ToList();

            // A word that is known decides, matched or not: a retired ingredient's word is reserved, and one two
            // ingredients share is no one's until Catalog's messages settle it.
            return distinct.Count == 1 && distinct[0].State == IngredientStates.Active
                ? (distinct[0].IngredientId, candidate.Reasons)
                : (null, []);
        }

        return (null, []);
    }
}
