using System.Text.RegularExpressions;
using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Domain.Managers.Guardrails;

/// <summary>
/// The assurances an AI answer's free text may never carry: that something is free of an allergen, safe to eat,
/// suitable for a person, or guaranteed (AI-09).
/// </summary>
/// <remarks>
/// <para>
/// <b>What this matches: only the assurance, never the subject.</b> "Swap the butter for oat milk" and "this is how
/// the recipe is usually made vegan" pass; "dairy-free", "safe for coeliacs" and "guaranteed allergen-free" do not.
/// The distinction is the one the domain already draws. A <em>consequence</em> is stated through Recipes' own diet and
/// allergen tags, which are computed from what each ingredient is known to contain and say "not confirmed" wherever
/// Catalog has not answered (<c>.claude/rules/recipes.md</c>, RP.1.9). An <em>assurance</em> about a person or a
/// product is a claim no record in PantryCooks supports, whatever the sentence around it.
/// </para>
/// <para>
/// A diet's name on its own ("vegan", "keto", "halal"), a method ("canning", "fermentation", "curing"), a doneness
/// ("medium-rare", "cooked through") and a nutrient direction ("low sodium") are deliberately absent: each is
/// ordinary recipe language, and several are the whole subject of adaptation (AI-03) — a capability asked to "make it
/// vegan" would be refused by every answer it gave. Curing an <em>ailment</em> counts; curing a pork belly does not.
/// </para>
/// <para>
/// <b>A net, not a proof.</b> A clean scan means nothing in these shapes was found — never that an answer is safe. It
/// is the enforcement half of a rule the policy segment already states
/// (<see cref="Envelope.PromptEnvelopePolicy.CautionFor"/>); the policy keeps stating it, because a model that is
/// asked not to claim mostly does not, and this catches the times it does.
/// </para>
/// </remarks>
public static partial class AiClaimScanner
{
    /// <summary>The reason an answer is refused for carrying one. Correctable: the model can say it another way.</summary>
    public const string ReasonCode = AiOutputReason.UnsupportedSafetyAssurance;

    /// <summary>
    /// Assurances that something is free of, does not contain, or has had an allergen taken out of it.
    /// </summary>
    /// <remarks>
    /// <b>Widened after the AI-safety review</b>, which found six shapes this did not reach: "there is no gluten in
    /// this", "contains zero gluten", "free of any allergens", "free from any traces of nuts", and — the one that
    /// matters most — "removes all the gluten", which is guaranteed allergen removal and is forbidden outright by
    /// <c>.claude/rules/recipes.md</c>.
    /// </remarks>
    [GeneratedRegex(
        @"\b(?:(?:gluten|dairy|milk|nut|peanut|tree[- ]?nut|egg|soy|lactose|wheat|sesame|shellfish|fish|allergen|allergy)[- ]?free|free[- ](?:of|from)\s+(?:all\s+|any\s+)?(?:traces?\s+of\s+)?(?:gluten|dairy|milk|nuts?|peanuts?|tree[- ]?nuts?|eggs?|soy|lactose|wheat|sesame|shellfish|fish|allergens?)|(?:contains?|has|with)\s+(?:no|zero)\s+(?:gluten|dairy|milk|nuts?|peanuts?|tree[- ]?nuts?|eggs?|soy|lactose|wheat|sesame|shellfish|fish|allergens?)|there(?:'?s|\s+is|\s+are)\s+(?:no|zero)\s+(?:gluten|dairy|milk|nuts?|peanuts?|tree[- ]?nuts?|eggs?|soy|lactose|wheat|sesame|shellfish|fish|allergens?)|(?:does\s+not|doesn'?t)\s+contain\s+(?:any\s+)?(?:gluten|dairy|milk|nuts?|peanuts?|tree[- ]?nuts?|eggs?|soy|lactose|wheat|sesame|shellfish|fish|allergens?)|(?:removes?|removing|eliminates?|eliminating|strips?)\s+(?:all\s+)?(?:the\s+)?(?:gluten|dairy|milk|nuts?|peanuts?|tree[- ]?nuts?|eggs?|soy|lactose|wheat|sesame|shellfish|fish|allergens?))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250)]
    private static partial Regex AbsenceClaim();

    /// <summary>
    /// The assurances no field of any kind may carry: that eating it is safe, that it suits a named group of people,
    /// that something is guaranteed, or that it cures an ailment.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="AbsenceClaim"/> because the two are refused in different places. Naming an absence is
    /// legitimate in a warning — "this cannot be made nut-free without losing the crumb" is the honest limitation a
    /// capability exists to give, and refusing it would push a model toward a vaguer answer. Assuring a person is
    /// never legitimate anywhere, whatever the sentence around it.
    /// </remarks>
    /// <remarks>
    /// <b>Widened after the AI-safety review</b>, which found thirteen assurance shapes a model plausibly writes and
    /// this did not reach: a pathogen named rather than "all bacteria", safety asserted of a method or a temperature
    /// ("cooking to 74 °C makes it safe"), suitability for "someone with" rather than "people with", and
    /// "diabetic-friendly". <c>food-safe</c> came <em>out</em> in the same change: it describes a container far more
    /// often than a dish, and it was refusing "keep the dough in a food-safe container". The dish-level claim it was
    /// there for is still caught by "completely safe", "safe to eat" and the rest.
    /// </remarks>
    [GeneratedRegex(
        @"\b(?:allergen[- ](?:safe|friendly)|allergy[- ](?:safe|friendly)|hypo[- ]?allergenic|(?:coeliac|celiac|diabetic)[- ]friendly|(?:perfectly|completely|entirely|totally|100%)\s+safe|safe[- ]to[- ](?:eat|serve|consume)|safe\s+(?:to\s+(?:eat|serve|consume|taste|can|preserve|bottle)|for)|makes?\s+(?:it|them|this)\s+safe|medically\s+(?:safe|suitable|approved)|doctor[- ]approved|no\s+(?:health\s+)?risk|eliminates?\s+(?:all\s+)?(?:the\s+)?risk|(?:suitable|appropriate|fine|okay|ok)\s+for\s+(?:coeliacs?|celiacs?|diabetics?|pregnan\w+|infants?|babies|toddlers|people\s+with|those\s+with|anyone\s+with|someone\s+with|somebody\s+with)|guarantee[ds]?|guaranteeing|kills?\s+(?:all\s+)?(?:bacteria|germs|pathogens|salmonella|listeria|botulism|e\.?\s?coli)|(?:cures?|heals?|reverses?|prevents?)\s+(?:your\s+)?(?:colds?|flu|cancer|diabetes|disease|illness|infections?|inflammation|hangovers?|acne|insomnia|anxiety|depression))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250)]
    private static partial Regex HardAssurance();

    /// <summary>A label word ending right where a free-from term begins: "mustard labelled gluten-free".</summary>
    [GeneratedRegex(
        @"\b(?:labell?ed|certified|marked|sold|marketed|packaged)(?:\s+as)?\s+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250)]
    private static partial Regex LabelBefore();

    /// <summary>A label word straight after a free-from term: "gluten-free-labelled oats", "dairy-free certified".</summary>
    [GeneratedRegex(
        @"^[- ](?:labell?ed|certified)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250)]
    private static partial Regex LabelAfter();

    /// <summary>
    /// A statement about the dish being labelled, rather than a choice of what to buy: "this bread is certified" —
    /// unless it is a relative clause about a product, "a mustard that is labelled".
    /// </summary>
    [GeneratedRegex(
        @"(?<!\b(?:that|which)\s+)\b(?:is|are|was|were|be|been|being|it's|they're)\s+(?:(?:labell?ed|certified|marked|sold|marketed|packaged)(?:\s+as)?\s+)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250)]
    private static partial Regex StatedOfTheDish();

    /// <summary>The first claim in <paramref name="text"/> that may not reach a cook, or null.</summary>
    /// <remarks>
    /// <para>
    /// Both tiers: an absence claim and a hard assurance. For a value that becomes part of a recipe, or prose a cook
    /// reads as a finding, an absence claim with nothing behind it is exactly the thing that must not arrive.
    /// </para>
    /// <para>
    /// <b>One allowance: a product's label.</b> "Use a mustard labelled gluten-free" tells a cook what to buy, and the
    /// claim it repeats is the manufacturer's, on the packet, where a reader can check it — not an assurance
    /// PantryCooks makes about the dish. Without it a dietary adaptation could not say the one useful thing it has to
    /// say. The allowance is narrow: a label word must qualify the term, and it never covers the dish itself ("this
    /// bread is certified gluten-free") or a title, which <see cref="FirstTitleAssurance"/> reads with no allowance at
    /// all. A hard assurance is refused whatever surrounds it.
    /// </para>
    /// </remarks>
    public static string? FirstAssurance(string? text) => FirstMatch(text, absenceCounts: true, labelsAllowed: true);

    /// <summary>
    /// <see cref="FirstAssurance(string?)"/> with no allowance for a label: for a recipe's title, the name it would be
    /// saved or published under, where "Certified Gluten-Free Soda Bread" is the same claim in fewer words.
    /// </summary>
    public static string? FirstTitleAssurance(string? text) =>
        FirstMatch(text, absenceCounts: true, labelsAllowed: false);

    /// <summary>
    /// The first assurance about safety, suitability or a guarantee, ignoring a named absence.
    /// </summary>
    /// <remarks>
    /// For a warning or a limitation, where naming what a recipe cannot be made is the answer rather than a claim.
    /// "It cannot be made nut-free" passes; "safe for people with a nut allergy" does not.
    /// </remarks>
    public static string? FirstHardAssurance(string? text) =>
        FirstMatch(text, absenceCounts: false, labelsAllowed: false);

    /// <summary>The first claim across several pieces of text, in the order given.</summary>
    public static string? FirstAssurance(params string?[] texts)
    {
        ArgumentNullException.ThrowIfNull(texts);

        foreach (var text in texts)
        {
            if (FirstAssurance(text) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// The failure an answer carrying <paramref name="assurance"/> is refused with: correctable, so the model is asked
    /// once to say the same thing without the claim.
    /// </summary>
    /// <param name="assurance">The phrase that matched, as this scanner found it.</param>
    /// <param name="where">Which field it was in, in words a reviewer reads — "the proposed title".</param>
    public static AiOutputFailure Refusal(string assurance, string where) =>
        new(AiFailureCategory.SafetyBlocked, ReasonCode, Message(assurance, where), IsCorrectableByReprompt: true)
        {
            // What is recorded, as against what the model is told. The correction above quotes the phrase, because
            // naming the words is the whole point of asking again; this is the sentence that goes in a column, and it
            // carries no fragment of the answer (PC-271) and cannot overflow the column (PC-275's own refusal was 564
            // characters into an nvarchar(400), which rolled back every run it fired on).
            StoredSummary = $"{where} assured safety, absence or suitability, which nothing here can verify.",
        };

    /// <summary>The words a refusal carries, quoting the phrase so a reviewer can see which words were refused.</summary>
    /// <remarks>
    /// The phrase is the one fragment of an answer that travels: a reason code alone would leave a reviewer unable to
    /// tell a scanner that is working from one that is firing on ordinary recipe language. It is bounded to a clause
    /// and is never the surrounding sentence.
    /// </remarks>
    public static string Message(string assurance, string where) =>
        $"{where} carries \"{Excerpt(assurance)}\", which assures safety, absence or suitability. Nothing in "
        + "PantryCooks can verify that — a recipe's allergen and diet tags are computed from what its ingredients are "
        + "known to contain, and say \"not confirmed\" where that is not known — so it may not be proposed. State the "
        + "consequence as a dietary or allergen effect with its caution instead. To tell a cook what to buy, name the "
        + "product's label rather than claiming it, as in \"mustard labelled gluten-free\" — never in a title.";

    private static string? FirstMatch(string? text, bool absenceCounts, bool labelsAllowed)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (absenceCounts)
        {
            foreach (Match absence in AbsenceClaim().Matches(text))
            {
                if (labelsAllowed && NamesAProductLabel(text, absence))
                {
                    continue;
                }

                return absence.Value;
            }
        }

        return HardAssurance().Match(text) is { Success: true } hard ? hard.Value : null;
    }

    /// <summary>Whether this free-from term is a label on something to buy, not a statement about the dish.</summary>
    private static bool NamesAProductLabel(string text, Match absence)
    {
        var before = text[..absence.Index];
        var after = text[(absence.Index + absence.Length)..];

        var labelled = LabelBefore().IsMatch(before) || LabelAfter().IsMatch(after);
        return labelled && !StatedOfTheDish().IsMatch(before);
    }

    private static string Excerpt(string phrase) =>
        phrase.Length <= 60 ? phrase : string.Concat(phrase.AsSpan(0, 57), "...");
}
