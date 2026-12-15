using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Ai.Contracts;

/// <summary>
/// The sizes the three submission-assist capabilities are held to (AI-04, RP.3.6), published so the asking service
/// and the AI service agree on them without either guessing.
/// </summary>
/// <remarks>
/// Each is a bound on what a model may answer, enforced by a validator that refuses the whole answer rather than
/// trimming it: an answer cut down to fit is an answer nobody gave.
/// </remarks>
public static class RecipeAssistLimits
{
    /// <summary>
    /// The most taxonomy terms a model may name to one facet. Three, because this is a proposal a cook reads: a
    /// facet filled to the server's own ten would be a list to prune rather than a suggestion to accept.
    /// </summary>
    public const int MaxTermsPerFacet = 3;

    /// <summary>
    /// The most ingredient lines of one recipe any of the three capabilities reads. A recipe longer than this is
    /// read as far as this and says so, rather than the request growing without bound.
    /// </summary>
    public const int MaxLinesRead = 60;

    /// <summary>
    /// The most method steps read. The tags capability reads the method; the other two do not.
    /// </summary>
    public const int MaxStepsRead = 40;

    /// <summary>
    /// The most candidate ingredients offered for one unread line. Domain code filters and the model ranks
    /// (<c>.claude/rules/ai.md</c>); ten is as many as a person would consider.
    /// </summary>
    public const int MaxCandidatesPerLine = 10;

    /// <summary>
    /// The most taxonomy term keys that may be offered in one prompt. Above it the capability fails with a reason
    /// rather than offering a shortened list: a model held to a list it was shown only part of would be refused for
    /// a key that is genuinely on PantryCooks' own.
    /// </summary>
    public const int MaxTermsOffered = 600;

    /// <summary>
    /// The most kilocalories one ingredient line may be estimated at. A line above it is a figure nobody can account
    /// for, not a rich dish: a kilogram of oil is about 8,800.
    /// </summary>
    public const int MaxKcalPerLine = 20_000;

    /// <summary>The most grams of one macronutrient one line may be estimated at.</summary>
    public const int MaxGramsPerLine = 5_000;
}

/// <summary>
/// A model has read a member's own draft and proposed the taxonomy terms it would be browsed by (AI-04, RP.3.6).
/// Recipes stores it beside the recipe and shows it to the author under a generated label.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing is on the recipe.</b> Terms reach a recipe only through the author's own save, through the same
/// content rules every other save goes through (PC-304). A consumer that wrote these onto a recipe would be the
/// failure the word "proposes" exists to prevent (<c>.claude/rules/ai.md</c>, "Output lifecycle and labeling").
/// </para>
/// <para>
/// Keys rather than ids: the model is shown and answers the keys Catalog publishes, and the AI service resolves
/// nothing it was not given. Recipes looks each key up in its own projection when the author accepts, and a key its
/// projection does not offer is simply not proposed — the same answer a key Catalog has retired gets.
/// </para>
/// <para>
/// The capability's own result, beside <see cref="AiTaskCompletedV1"/> rather than instead of it, written to the
/// outbox by the run pipeline in the transaction that settles the hold (PC-270, PC-292).
/// </para>
/// </remarks>
/// <param name="TaskId">The task Recipes asked for, which is how it matches the answer to what it asked about.</param>
/// <param name="RecipeId">The draft that was read, as Recipes named it.</param>
/// <param name="AccountId">The author the run acted for, whose own allowance paid for it; revalidated by Recipes.</param>
/// <param name="Terms">The terms proposed, in the model's own order within each facet; empty when it named none.</param>
/// <param name="ModelName">What answered, for the provenance line beneath the label.</param>
/// <param name="PromptTemplateId">The template it answered from.</param>
/// <param name="PromptTemplateVersion">That template's version.</param>
/// <param name="ProposedAt">When the answer was accepted.</param>
[IntegrationEvent("Ai.RecipeTagsProposed", 1)]
public sealed record RecipeTagsProposedV1(
    Guid TaskId,
    Guid RecipeId,
    string AccountId,
    IReadOnlyList<ProposedTaxonomyTermV1> Terms,
    string ModelName,
    string PromptTemplateId,
    string PromptTemplateVersion,
    DateTimeOffset ProposedAt) : IIntegrationEvent, IAccountMessage;

/// <summary>One taxonomy term a model proposed, by the facet and key Catalog publishes.</summary>
/// <param name="Facet">One of Catalog's facets, as the recipe's own terms name them.</param>
/// <param name="Key">The term's key within that facet — <c>middle-eastern</c>.</param>
/// <param name="Position">Its place among the facet's proposals, from 1: the model's own order of confidence.</param>
public sealed record ProposedTaxonomyTermV1(string Facet, string Key, int Position);

/// <summary>
/// A model has read the ingredient lines PantryCooks' own parser was not sure of and said, for each, which of the
/// candidates PantryCooks offered is the ingredient it names (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>A proposal, and not a parse.</b> A line's parse is trusted — shown publicly, read by pantry match, and used
/// to work out the recipe's allergen flags — only when it is <c>parsed</c> or <c>confirmed</c> (PC-145), and
/// <c>confirmed</c> is a person's reading. Accepting one of these is that person's reading; until then the line is
/// exactly as the parser left it.
/// </para>
/// <para>
/// Only lines whose own parse was <c>needs-review</c> are ever named here, and only an ingredient from the
/// candidates Recipes' own matcher found for that line. The model ranks what domain code filtered; it never names an
/// ingredient nobody offered it, and an answer that does is refused whole.
/// </para>
/// </remarks>
/// <param name="TaskId">The task Recipes asked for.</param>
/// <param name="RecipeId">The draft that was read.</param>
/// <param name="AccountId">The author the run acted for; revalidated by Recipes.</param>
/// <param name="Lines">One entry per line the model chose an ingredient for; empty when it chose none.</param>
/// <param name="ModelName">What answered.</param>
/// <param name="PromptTemplateId">The template it answered from.</param>
/// <param name="PromptTemplateVersion">That template's version.</param>
/// <param name="ProposedAt">When the answer was accepted.</param>
[IntegrationEvent("Ai.RecipeLineParsesProposed", 1)]
public sealed record RecipeLineParsesProposedV1(
    Guid TaskId,
    Guid RecipeId,
    string AccountId,
    IReadOnlyList<ProposedLineIngredientV1> Lines,
    string ModelName,
    string PromptTemplateId,
    string PromptTemplateVersion,
    DateTimeOffset ProposedAt) : IIntegrationEvent, IAccountMessage;

/// <summary>
/// Which canonical ingredient a model says one unread line names, by Catalog's own id.
/// </summary>
/// <remarks>
/// The id rather than the key, because the AI service was handed both: it answers with the candidate it was offered,
/// resolved from the answer's key against the candidates for that line and nothing else.
/// </remarks>
/// <param name="IngredientLineId">The line, as Recipes named it.</param>
/// <param name="IngredientId">Catalog's id for the candidate the model chose.</param>
/// <param name="IngredientKey">That candidate's key, for the words a page shows beside the proposal.</param>
/// <param name="TextFingerprint">
/// <c>RecipeAssistFingerprint.Of</c> the line's text as the model was shown it, so the reading can be held to the
/// words it was made of. A reading accepted onto a line its author has since rewritten would confirm the wrong
/// ingredient, and a confirmed parse is what a recipe's allergen flags are computed from (PC-145, RP.1.9). A hash,
/// not the words: the only question anybody asks of it is whether they have changed.
/// </param>
public sealed record ProposedLineIngredientV1(
    Guid IngredientLineId, Guid IngredientId, string IngredientKey, string TextFingerprint);

/// <summary>
/// A model has estimated what each ingredient line of a member's own draft contributes (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Per line, and nothing per serving.</b> The model is asked about one line at a time and totals nothing; Recipes
/// adds the known lines up and divides by the serving count its author entered. That is not a convention but the
/// policy every prompt carries: scaling, conversion and totals are deterministic domain code, never a model's
/// (<c>.claude/rules/ai.md</c>). A figure a model computed would disagree with the one the cook is shown.
/// </para>
/// <para>
/// <b>Unknown is an answer and zero is a different one.</b> A line the model could not read reports
/// <see cref="EstimatedLineNutritionV1.Known"/> false with every figure zero, and Recipes shows it as missing — never
/// as nothing (<c>.claude/rules/recipes.md</c>: missing data is shown as missing, never as zero).
/// </para>
/// <para>
/// Everything derived from it is labeled an estimate, is never a health or medical claim, and has no public surface
/// in this prompt: the nutrition panel a visitor reads is RP.10.12's, from the source RP.10.11 chooses.
/// </para>
/// </remarks>
/// <param name="TaskId">The task Recipes asked for.</param>
/// <param name="RecipeId">The draft that was read.</param>
/// <param name="AccountId">The author the run acted for; revalidated by Recipes.</param>
/// <param name="Lines">One entry per line the model was asked about, known or not.</param>
/// <param name="ModelName">What answered.</param>
/// <param name="PromptTemplateId">The template it answered from.</param>
/// <param name="PromptTemplateVersion">That template's version.</param>
/// <param name="EstimatedAt">When the answer was accepted.</param>
[IntegrationEvent("Ai.RecipeNutritionEstimated", 1)]
public sealed record RecipeNutritionEstimatedV1(
    Guid TaskId,
    Guid RecipeId,
    string AccountId,
    IReadOnlyList<EstimatedLineNutritionV1> Lines,
    string ModelName,
    string PromptTemplateId,
    string PromptTemplateVersion,
    DateTimeOffset EstimatedAt) : IIntegrationEvent, IAccountMessage;

/// <summary>What one ingredient line is estimated to contribute, or that it could not be read.</summary>
/// <param name="IngredientLineId">The line, as Recipes named it.</param>
/// <param name="Known">
/// Whether the model could read the line at all. False means every figure is zero and means nothing is known —
/// which is not the same fact as a line that genuinely contributes nothing.
/// </param>
/// <param name="Kcal">Estimated energy in kilocalories for the amount the line states.</param>
/// <param name="ProteinGrams">Estimated protein in grams.</param>
/// <param name="FatGrams">Estimated fat in grams.</param>
/// <param name="CarbohydrateGrams">Estimated carbohydrate in grams.</param>
public sealed record EstimatedLineNutritionV1(
    Guid IngredientLineId,
    bool Known,
    int Kcal,
    int ProteinGrams,
    int FatGrams,
    int CarbohydrateGrams);
