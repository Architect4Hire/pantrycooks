using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Domain.Managers.Guardrails;

/// <summary>What a warning attached to an AI answer is telling the cook.</summary>
/// <remarks>
/// <para>
/// Assumptions live here rather than in a free text field, so a review panel renders one uniform list and an
/// assumption cannot be presented with less weight than a caution.
/// </para>
/// <para>
/// None of them is a safety verdict: an answer with no <see cref="SafetyCaution"/> has not been found safe, it has
/// simply not been flagged (<c>.claude/rules/ai.md</c>: uncertainty is surfaced rather than smoothed over).
/// </para>
/// </remarks>
public enum AiWarningKind
{
    /// <summary>Not declared. Never valid on a stored row.</summary>
    Unspecified = 0,

    /// <summary>Something the model took as given because the source did not say.</summary>
    Assumption = 1,

    /// <summary>A culinary caution: plausible, but worth the cook's judgement.</summary>
    CulinaryCaution = 2,

    /// <summary>
    /// Wording that does not scale or convert — "to taste", a package size, a pan constraint. Named by
    /// <c>.claude/rules/recipes.md</c> as a review flag rather than something to rewrite silently.
    /// </summary>
    NonScalableLanguage = 3,

    /// <summary>A claim with no vetted source behind it, which must not be presented as established.</summary>
    UnverifiedClaim = 4,

    /// <summary>
    /// Touches preservation, temperature, allergens or dietary suitability. The one kind that is carried forward
    /// (<see cref="AiSafetyWarnings"/>), and never a guarantee in either direction.
    /// </summary>
    SafetyCaution = 5,

    /// <summary>
    /// A question the model has for the cook, distinct from an <see cref="Assumption"/>: an assumption is what it took
    /// as given, this is what it declined to guess at all.
    /// </summary>
    UnresolvedQuestion = 6,

    /// <summary>
    /// Something asked for that could not be done, in full or in part, and why. Distinct from the cautions on purpose:
    /// those qualify a change that was made, this says something was not done, and a page should not have to infer the
    /// difference from wording.
    /// </summary>
    Limitation = 7,
}

/// <summary>One warning on an AI answer: its kind and the sentence a cook reads.</summary>
/// <param name="Kind">Which kind of warning it is.</param>
/// <param name="Text">The sentence, in the model's words, already scanned by <see cref="AiClaimScanner"/>.</param>
public sealed record AiSafetyWarning(AiWarningKind Kind, string Text);

/// <summary>
/// The guardrail that keeps an allergen warning visible on an adapted recipe (AI-09).
/// </summary>
/// <remarks>
/// <para>
/// <b>The requirement, stated exactly.</b> "Allergen warnings stay visible on adapted recipes" means that an answer
/// derived from a recipe carries forward every <see cref="AiWarningKind.SafetyCaution"/> that recipe carried. A
/// vegan adaptation of a dish that warned about shellfish stock still warns about it, and a model that quietly
/// dropped the warning because the swap it proposed looked unrelated has produced a less cautious page than the one
/// it started from. That is the failure this closes.
/// </para>
/// <para>
/// <b>Carried, not re-derived.</b> This never decides whether a warning is still true: a model is not allowed to
/// decide that an allergen has gone (<c>.claude/rules/recipes.md</c>: never infer allergen absence from missing
/// data), and neither is this function. A recipe's allergen and diet tags are Recipes' own deterministic computation
/// from Catalog's per-ingredient answers, recomputed on every read, so the tags the cook sees are always current
/// whatever an adaptation said. The cautions here are the prose beside them.
/// </para>
/// <para>
/// <b>Nothing calls it yet, and that is honest.</b> RP.3.3 builds no capability, so there is no adapted recipe to
/// carry a warning onto: adaptation is AI-03 (RP.7.3) and it is the first caller. The function, its refusal and its
/// tests ship now because they are the guardrail that capability must use rather than invent — which is what
/// RP.3.3's scope asks for.
/// </para>
/// </remarks>
public static class AiSafetyWarnings
{
    /// <summary>
    /// Every warning the answer should carry: its own, plus every safety caution of the source that it dropped.
    /// </summary>
    /// <param name="source">The warnings the recipe or answer this was derived from carried.</param>
    /// <param name="answer">The warnings the model's answer carried.</param>
    /// <returns>
    /// The answer's warnings with the source's missing safety cautions appended, in the source's order after the
    /// answer's own, and the cautions that were missing.
    /// </returns>
    /// <remarks>
    /// Appending rather than refusing outright is deliberate for the <em>result</em>: a dropped caution is restored,
    /// so a cook is never shown less than the source said even if a capability chooses to accept the answer. Whether
    /// the answer is accepted at all is <see cref="Refusal"/>'s to decide, and a capability that wants the stricter
    /// behaviour refuses on a non-empty <c>Dropped</c>.
    /// </remarks>
    public static (IReadOnlyList<AiSafetyWarning> Warnings, IReadOnlyList<AiSafetyWarning> Dropped) CarryForward(
        IReadOnlyList<AiSafetyWarning> source, IReadOnlyList<AiSafetyWarning> answer)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(answer);

        // Compared on the sentence, ignoring case and surrounding space: a model that restates a caution in the same
        // words has carried it, and one that paraphrased it has not — which this counts as dropped on purpose. A
        // paraphrase the capability wants to accept is a capability's decision, taken with the dropped list in hand,
        // not a judgement about wording made here.
        var carried = answer
            .Where(warning => warning.Kind is AiWarningKind.SafetyCaution)
            .Select(warning => warning.Text.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var dropped = source
            .Where(warning => warning.Kind is AiWarningKind.SafetyCaution && !carried.Contains(warning.Text.Trim()))
            .ToList();

        return dropped.Count == 0 ? (answer, []) : ([.. answer, .. dropped], dropped);
    }

    /// <summary>
    /// The failure an answer that dropped a source's safety caution is refused with: correctable, so the model is
    /// asked once to answer again with the caution kept.
    /// </summary>
    /// <param name="dropped">What went missing, as <see cref="CarryForward"/> reported it.</param>
    public static AiOutputFailure Refusal(IReadOnlyList<AiSafetyWarning> dropped)
    {
        ArgumentNullException.ThrowIfNull(dropped);

        if (dropped.Count == 0)
        {
            throw new ArgumentException("Nothing was dropped, so there is nothing to refuse.", nameof(dropped));
        }

        return new AiOutputFailure(
            AiFailureCategory.SafetyBlocked,
            AiOutputReason.SafetyWarningDropped,
            $"the answer left out {dropped.Count} safety caution(s) the recipe it was derived from carries, so it "
            + "would be shown with less caution than its source. Answer again, keeping every safety caution; a "
            + "caution is never removed because a change appeared unrelated to it, and whether an allergen is still "
            + "present is not yours to decide.",
            IsCorrectableByReprompt: true)
        {
            // The count, never the cautions themselves: a dropped caution is the source's words, and a column is not
            // where they belong. Bounded for the same reason the claim refusal is.
            StoredSummary = $"the answer left out {dropped.Count} safety caution(s) its source carries.",
        };
    }
}
