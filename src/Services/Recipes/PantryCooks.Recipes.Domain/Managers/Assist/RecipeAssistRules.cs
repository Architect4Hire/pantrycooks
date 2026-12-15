using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Text;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;

namespace PantryCooks.Recipes.Domain.Managers.Assist;

/// <summary>
/// Which canonical ingredients one unread line might name (AI-04, RP.3.6): deterministic domain code, over the same
/// projection and the same grammar the parser itself uses.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the filtering half of "domain code filters, the model ranks"</b> (<c>.claude/rules/ai.md</c>). The
/// parser's own rule is that exactly one active ingredient holding a form is the match and anything else is no match
/// (PC-143); the question here is the looser one a person would ask — which ingredients hold any of this line's words
/// at all — and the answer is the shortlist a model is allowed to choose from. It is never a match and never written
/// anywhere: an ingredient reaches a line only when its author accepts it.
/// </para>
/// <para>
/// <b>Why it looks at single words and the parser does not.</b> The grammar looks a phrase up whole and never splits
/// one that joins two foods, because a split would be a guess (RP.1.8). That is right for a stored parse, and it is
/// why the commonest failure — <c>no-ingredient</c>, where nothing in the line matched anything — would otherwise
/// have nothing to offer at all. So this also asks each word of the item on its own: "boneless skinless chicken
/// thighs" matches nothing whole, and "chicken" is a candidate a person would consider. Still a closed list of
/// Catalog's own ingredients, still deterministic, and still nobody's answer until a person gives it.
/// </para>
/// <para>
/// Order is the grammar's own candidate forms first, then the item's words in the order they were written, so the
/// same line against the same catalogue always offers the same shortlist in the same order. Nothing here scores,
/// weighs or guesses.
/// </para>
/// </remarks>
internal static class IngredientCandidates
{
    /// <summary>
    /// Every form a line's candidates are looked up by: the grammar's own, then each word of the item and its
    /// singular forms.
    /// </summary>
    /// <remarks>
    /// Read twice by two paths that must agree — once to ask the projection which ingredients hold these forms, and
    /// once to walk them in order — so it is one method and not two lists.
    /// </remarks>
    public static IReadOnlyList<string> FormsOf(LineReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        var forms = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // The item's own forms first, then the other phrases in the line — an alternative after "or", a part after
        // the item's comma — because the item is what the line is mostly about.
        foreach (var candidate in reading.Candidates.Concat(
            (reading.Others ?? []).SelectMany(other => other.Candidates)))
        {
            if (seen.Add(candidate.Form))
            {
                forms.Add(candidate.Form);
            }
        }

        // Then each word of the item on its own, in the order it was written, with the fixed English plural rules
        // the grammar uses for a whole phrase.
        foreach (var word in MatchingForm.Normalize(reading.Item).Split(
            ' ', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var form in new[] { word }.Concat(MatchingForm.SingularCandidates(word, IngredientLineGrammar.Locale)))
            {
                if (form.Length > 1 && seen.Add(form))
                {
                    forms.Add(form);
                }
            }
        }

        return forms;
    }

    /// <summary>
    /// The ingredients whose words include one of the forms this line offers, best form first, at most
    /// <see cref="RecipeAssistLimits.MaxCandidatesPerLine"/> of them.
    /// </summary>
    /// <param name="reading">The grammar's reading of the line, which carries the forms to look it up by.</param>
    /// <param name="hits">Which ingredients hold each form, from the projection.</param>
    public static IReadOnlyList<Guid> For(
        LineReading reading, IReadOnlyDictionary<string, IReadOnlyList<WordHit>> hits)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(hits);

        var found = new List<Guid>();
        var seen = new HashSet<Guid>();

        foreach (var form in FormsOf(reading))
        {
            if (!hits.TryGetValue(form, out var holders))
            {
                continue;
            }

            foreach (var hit in holders)
            {
                // Active only. A retired ingredient's word is reserved rather than offered (PC-143), and offering one
                // would be offering a choice an accept would then refuse.
                if (hit.State == IngredientStates.Active && seen.Add(hit.IngredientId))
                {
                    found.Add(hit.IngredientId);

                    if (found.Count == RecipeAssistLimits.MaxCandidatesPerLine)
                    {
                        return found;
                    }
                }
            }
        }

        return found;
    }
}

/// <summary>
/// The nutrition estimate's arithmetic (AI-04, RP.3.6): the known lines added up and divided by the serving count
/// the recipe's author entered.
/// </summary>
/// <remarks>
/// <para>
/// <b>Here and nowhere else.</b> The model estimated one line at a time and totalled nothing, because totals and
/// scaling are deterministic domain code (<c>.claude/rules/ai.md</c>); the browser renders what this works out and
/// computes nothing of its own (<c>.claude/rules/frontend.md</c>). Worked out on every read and stored nowhere, like
/// a recipe's total time (PC-122), so a line that changes cannot leave a stale total behind it.
/// </para>
/// <para>
/// <b>Unknown lines are counted, not quietly dropped.</b> They contribute nothing to the figures and are reported as
/// a count beside them, so a cook reads "3 of 11 lines could not be read" rather than a total that looks complete.
/// Missing data is shown as missing and never as zero (<c>.claude/rules/recipes.md</c>).
/// </para>
/// </remarks>
internal static class RecipeNutritionEstimate
{
    /// <summary>
    /// The estimate per serving, or null when there is nothing to divide by, or no line of the recipe was read.
    /// </summary>
    /// <param name="lines">Every line the model answered about, known or not.</param>
    /// <param name="recipeLines">
    /// How many ingredient lines the recipe actually has. <b>Not the number answered about</b>: a model is shown at
    /// most <c>RecipeAssistLimits.MaxLinesRead</c> of them and a blank line is not shown at all, so a recipe longer
    /// than that has lines that went into no figure and were never reported as unknown either — which would make a
    /// partial total read as complete (found by the AI-safety review).
    /// </param>
    /// <param name="servings">The serving count the recipe's author entered.</param>
    public static RecipeAssistNutritionServiceModel? PerServing(
        IReadOnlyList<(bool Known, int Kcal, int ProteinGrams, int FatGrams, int CarbohydrateGrams)> lines,
        int recipeLines,
        int? servings)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (servings is not > 0 || lines.Count == 0)
        {
            return null;
        }

        var known = lines.Where(line => line.Known).ToList();

        if (known.Count == 0)
        {
            // Not one line was read. There is no figure to give, so none is given: a total of zero would be a claim
            // that the dish contains nothing, which is the one thing a nutrition figure may not say
            // (`.claude/rules/recipes.md`: missing data is shown as missing, never as zero).
            return null;
        }

        return new RecipeAssistNutritionServiceModel(
            servings.Value,
            known.Count,

            // Every line of the recipe that is in none of these figures: the ones the model could not read, and the
            // ones it was never shown.
            Math.Max(0, recipeLines - known.Count),
            PerServing(known.Sum(line => (long)line.Kcal), servings.Value),
            PerServing(known.Sum(line => (long)line.ProteinGrams), servings.Value),
            PerServing(known.Sum(line => (long)line.FatGrams), servings.Value),
            PerServing(known.Sum(line => (long)line.CarbohydrateGrams), servings.Value));
    }

    /// <summary>
    /// One total divided by the servings, to the nearest whole unit, halves away from zero.
    /// </summary>
    /// <remarks>
    /// A long on the way in, because sixty lines at the per-line ceiling overflow an int and an estimate that
    /// overflowed would be a figure nobody could account for — the one thing a figure on a cook's screen may not be.
    /// </remarks>
    private static int PerServing(long total, int servings) =>
        (int)Math.Round((decimal)total / servings, MidpointRounding.AwayFromZero);
}

/// <summary>
/// What the generated label says about a proposal, in the AI service's own words (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// All three capabilities report <c>reading</c>: a model read the recipe and reported on it; nothing was drafted
/// and nothing was made. The value is the design system's own key for those words
/// (<c>PcGeneratedKind</c>, "Read by AI"), answered by the server so that no page chooses how plainly a cook is
/// told a model was involved (<c>.claude/rules/ai.md</c>, "Output lifecycle and labeling").
/// </remarks>
internal static class RecipeAssistLabel
{
    /// <summary>The kind every submission-assist proposal is labeled with.</summary>
    public const string Read = "reading";

    /// <summary>
    /// The provenance line under the label: what answered and from which prompt version, never the prompt itself
    /// (PC-271).
    /// </summary>
    public static string? Describe(string? modelName, string? templateId, string? templateVersion) =>
        modelName is null || templateId is null || templateVersion is null
            ? null
            : $"{modelName}, prompt {templateId} {templateVersion}";
}

/// <summary>
/// The field names the submission-assist funnel rows carry (RP.3.6, NF-11), so no facade writes a literal.
/// </summary>
/// <remarks>
/// Recorded from the facade and only when the operation succeeded, as every funnel row is
/// (<c>.claude/rules/analytics.md</c>). There is no text field and no field could hold one: not the recipe's words,
/// not a term's name, and not a figure a model answered.
/// </remarks>
internal static class RecipeAssistAnalytics
{
    public const string RecipeIdField = "recipeId";

    /// <summary>How many kinds one ask covered.</summary>
    public const string KindsField = "kindCount";

    /// <summary>Which kind was taken.</summary>
    public const string KindField = "kind";

    /// <summary>
    /// The funnel's own word for one kind: the AI service's kind without its <c>recipe.</c> prefix, because a choice
    /// value is a token and a token carries no dot (<c>AnalyticsChoices.AssistKinds</c>).
    /// </summary>
    public static string ChoiceFor(string kind) => kind switch
    {
        RecipeAssistKinds.Tags => "tags",
        RecipeAssistKinds.Lines => "line-parse",
        RecipeAssistKinds.Nutrition => "nutrition",

        // No default that guesses. A kind added without a funnel word must fail here rather than record one the
        // catalogue does not offer, which the recorder would refuse anyway.
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No analytics choice is defined for this kind."),
    };
}
