using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Catalog.Domain.Managers.Ingredients;

// ViewModels: HTTP input. Every field is nullable and checked in Business, so a missing one is a field error with the
// operation's own code. A save replaces the whole ingredient, so each list must be sent, even empty: an allergen list
// is never cleared by leaving it out.

/// <summary>A name or a synonym in one locale: the singular as written, and its plural (none for a mass noun).</summary>
public sealed record IngredientTermViewModel(string? Locale, string? Singular, string? Plural);

/// <summary>
/// What is known about one allergen: <c>contains</c> or <c>does-not-contain</c>, its source and what it rests on. An
/// allergen not listed is not confirmed.
/// </summary>
public sealed record AllergenFlagViewModel(string? Allergen, string? Status, string? Source, string? Citation);

/// <summary>
/// Whether the ingredient suits one diet (RP.1.9): <c>vegetarian</c>, <c>vegan</c> or <c>gluten-free</c>; <c>suitable</c> or
/// <c>not-suitable</c>; its source (<c>editor-review</c>) and what it rests on. A diet not listed is not confirmed.
/// </summary>
public sealed record DietAnswerViewModel(string? Diet, string? Status, string? Source, string? Citation);

/// <summary>So many grams for an amount of a volume unit ("120 g per 1 cup"), and where the figure comes from.</summary>
public sealed record DensityViewModel(decimal? Grams, decimal? Amount, string? Unit, string? Citation);

/// <summary>A link to a food in a nutrition database.</summary>
public sealed record NutritionLinkViewModel(string? Source, string? ExternalId);

/// <summary>A new ingredient. Its <see cref="Key"/> is chosen once and never changes.</summary>
public sealed record CreateIngredientViewModel(
    string? Key,
    IReadOnlyList<IngredientTermViewModel?>? Names,
    IReadOnlyList<IngredientTermViewModel?>? Synonyms,
    string? Aisle,
    DensityViewModel? Density,
    IReadOnlyList<AllergenFlagViewModel?>? Allergens,
    IReadOnlyList<NutritionLinkViewModel?>? Nutrition,
    IReadOnlyList<DietAnswerViewModel?>? Diets = null,
    string? Measure = null);

/// <summary>
/// The whole ingredient, as the editor screen sends it, with the <see cref="Version"/> it was read at. Every list is
/// sent, even empty — except <see cref="Diets"/>, which arrived later (RP.1.9): left out, the ingredient's diet answers
/// are kept, so a client that predates them cannot clear them; an empty list clears them. <see cref="Measure"/> arrived
/// later still (RP.2.2) and is kept the same way: left out, the ingredient's answer stands; <c>unanswered</c> clears it.
/// </summary>
public sealed record SaveIngredientViewModel(
    int? Version,
    IReadOnlyList<IngredientTermViewModel?>? Names,
    IReadOnlyList<IngredientTermViewModel?>? Synonyms,
    string? Aisle,
    DensityViewModel? Density,
    IReadOnlyList<AllergenFlagViewModel?>? Allergens,
    IReadOnlyList<NutritionLinkViewModel?>? Nutrition,
    IReadOnlyList<DietAnswerViewModel?>? Diets = null,
    string? Measure = null);

/// <summary>
/// Merges this ingredient into <see cref="IntoIngredientId"/>, each named at the version it was read at. This one then
/// answers as the other: its words become the other's synonyms, and it is never offered again.
/// </summary>
public sealed record MergeIngredientViewModel(int? Version, Guid? IntoIngredientId, int? IntoVersion);

/// <summary>Retires or reinstates the ingredient, named at the version it was read at.</summary>
public sealed record IngredientStateViewModel(int? Version);

// ServiceModels: application output.

/// <summary>A word and its plural.</summary>
public sealed record TermServiceModel(string Singular, string? Plural);

/// <summary>A word and its plural in one locale.</summary>
public sealed record LocalizedTermServiceModel(string Locale, string Singular, string? Plural);

/// <summary>A reference term and its words in the locale asked for.</summary>
public sealed record VocabularyTermServiceModel(string Key, string Name);

/// <summary>A measurement unit and its words in the locale asked for.</summary>
public sealed record UnitServiceModel(string Key, string Name, string Plural, string Abbreviation, string Dimension, string System);

/// <summary>The lengths and counts the editor screen holds a form to before the server refuses.</summary>
public sealed record CatalogLimitsServiceModel(int KeyMaxLength, int TermMaxLength, int MaxSynonymsPerLocale, int CitationMaxLength, int QueryMaxLength);

/// <summary>
/// Everything an ingredient may refer to, in one locale (<c>GET /api/v1/catalog/reference</c>): the locales the
/// catalogue supports, aisles, the nine major food allergens, diets, measurement units and nutrition sources.
/// </summary>
public sealed record CatalogReferenceServiceModel(
    string Locale,
    IReadOnlyList<string> Locales,
    IReadOnlyList<VocabularyTermServiceModel> Aisles,
    IReadOnlyList<VocabularyTermServiceModel> Allergens,
    IReadOnlyList<VocabularyTermServiceModel> Diets,
    IReadOnlyList<UnitServiceModel> Units,
    IReadOnlyList<VocabularyTermServiceModel> NutritionSources,
    CatalogLimitsServiceModel Limits);

/// <summary>The ingredient a word means, and how the word matched.</summary>
/// <param name="MatchedBy"><c>name</c>, <c>name-plural</c>, <c>synonym</c>, <c>synonym-plural</c> or <c>inflection</c>.</param>
/// <param name="MatchedText">The catalogue's word that matched, as its editor wrote it.</param>
public sealed record IngredientMatchServiceModel(Guid Id, string Key, string Name, string? Plural, string MatchedBy, string MatchedText);

/// <summary>A lookup's answer. <see cref="Match"/> is null for a word the catalogue does not know: nothing is guessed.</summary>
public sealed record IngredientLookupServiceModel(string Query, string Locale, IngredientMatchServiceModel? Match);

/// <summary>Ingredients whose words start with what was typed, best first.</summary>
public sealed record IngredientSuggestionsServiceModel(string Query, string Locale, IReadOnlyList<IngredientMatchServiceModel> Items);

/// <summary>How heavy a volume of the ingredient is, as entered and as grams per millilitre.</summary>
public sealed record DensityServiceModel(decimal GramsPerMillilitre, decimal Grams, decimal Amount, string Unit, string Citation);

/// <summary>
/// One of the nine major food allergens and what is known about it in the ingredient: <c>contains</c>,
/// <c>does-not-contain</c>, or <c>not-confirmed</c> — which is never "free of" — with the source when there is one.
/// </summary>
public sealed record AllergenStatusServiceModel(string Allergen, string Name, string Status, string? Source, string? Citation);

/// <summary>A link to a food in a nutrition database.</summary>
public sealed record NutritionLinkServiceModel(string Source, string ExternalId);

/// <summary>
/// One diet and what is known about the ingredient for it (RP.1.9): <c>suitable</c>, <c>not-suitable</c>, or
/// <c>not-confirmed</c> — which is never "suitable" — with the source when there is one.
/// </summary>
public sealed record DietStatusServiceModel(string Diet, string Name, string Status, string? Source, string? Citation);

/// <summary>A diet answer as stored: always with its source.</summary>
public sealed record DietAnswerServiceModel(string Diet, string Status, string Source, string Citation);

/// <summary>
/// A canonical ingredient as anyone may read it, in one locale. A merged ingredient's key answers with the ingredient
/// it was merged into, saying so in <see cref="RedirectedFromKey"/>.
/// </summary>
public sealed record IngredientServiceModel(
    Guid Id,
    string Key,
    string Status,
    string Locale,
    string Name,
    string? Plural,
    IReadOnlyList<TermServiceModel> Synonyms,
    VocabularyTermServiceModel? Aisle,
    DensityServiceModel? Density,
    IReadOnlyList<AllergenStatusServiceModel> Allergens,
    IReadOnlyList<NutritionLinkServiceModel> Nutrition,
    string? RedirectedFromKey,
    IReadOnlyList<DietStatusServiceModel> Diets,
    string? Measure = null);

/// <summary>One row of the editors' list.</summary>
public sealed record AdminIngredientSummaryServiceModel(Guid Id, string Key, string Name, string Status, string? Aisle, DateTimeOffset UpdatedAt);

/// <summary>A page of the editors' list, ordered by key; <see cref="NextCursor"/> is null on the last.</summary>
public sealed record AdminIngredientPageServiceModel(IReadOnlyList<AdminIngredientSummaryServiceModel> Items, string? NextCursor);

/// <summary>The ingredient a merged one now answers as.</summary>
public sealed record MergedIntoServiceModel(Guid Id, string Key, string Name);

/// <summary>An allergen flag as stored: always with its source.</summary>
public sealed record AllergenFlagServiceModel(string Allergen, string Status, string Source, string Citation);

/// <summary>A density as the editor entered it, and as grams per millilitre.</summary>
public sealed record AdminDensityServiceModel(decimal Grams, decimal Amount, string Unit, decimal GramsPerMillilitre, string Citation);

/// <summary>An ingredient as its editors see it: every locale, the stored flags only, and its <see cref="Version"/>.</summary>
public sealed record AdminIngredientServiceModel(
    Guid Id,
    string Key,
    string Status,
    int Version,
    MergedIntoServiceModel? MergedInto,
    IReadOnlyList<LocalizedTermServiceModel> Names,
    IReadOnlyList<LocalizedTermServiceModel> Synonyms,
    string? Aisle,
    AdminDensityServiceModel? Density,
    IReadOnlyList<AllergenFlagServiceModel> Allergens,
    IReadOnlyList<NutritionLinkServiceModel> Nutrition,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DietAnswerServiceModel> Diets,
    string? Measure = null);

/// <summary>
/// The answers a request may give for an ingredient's measure (RP.2.2): one of <c>IngredientMeasures</c>, or
/// <see cref="Unanswered"/> to clear it. A save that leaves it out keeps the ingredient's answer.
/// </summary>
public static class IngredientMeasureRequests
{
    public const string Unanswered = "unanswered";
}

public static class CatalogErrorCodes
{
    /// <summary>
    /// A lookup or suggestion with no usable words, a taxonomy read for a facet there is not (RP.1.6), or any read in
    /// a locale the catalogue does not support.
    /// </summary>
    public const string LookupInvalid = "catalog.lookup.invalid";

    public const string IngredientInvalid = "catalog.ingredient.invalid";

    /// <summary>No ingredient has that id or key.</summary>
    public const string IngredientNotFound = "catalog.ingredient.not_found";

    /// <summary>
    /// The change was made from a version that is no longer the latest: another editor saved first. Nothing was
    /// written; read again, and the screen keeps what the editor typed.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "catalog.ingredient.stale.conflict";

    /// <summary>Another ingredient already has that key. A state conflict: choose another key.</summary>
    public const string KeyTaken = "catalog.ingredient.key_taken.conflict";

    /// <summary>
    /// A name or synonym is already another ingredient's word, so a lookup could not tell them apart. A state conflict:
    /// remove the word, or merge the two ingredients if they are the same.
    /// </summary>
    public const string TermTaken = "catalog.ingredient.term_taken.conflict";

    /// <summary>The ingredient has been merged into another and answers as it; it is no longer changed itself.</summary>
    public const string Merged = "catalog.ingredient.merged.conflict";

    /// <summary>
    /// The two ingredients disagree about an allergen (one contains it, the other is reviewed as not containing it).
    /// Nothing was merged: an editor settles which is right first.
    /// </summary>
    public const string MergeAllergenConflict = "catalog.ingredient.merge_allergens.conflict";

    /// <summary>
    /// The two ingredients disagree about a diet, or together their answers would contradict one another (vegan and
    /// made from milk). Nothing was merged: an editor settles which is right first (RP.1.9).
    /// </summary>
    public const string MergeDietConflict = "catalog.ingredient.merge_diets.conflict";

    /// <summary>The merge names itself, an unknown ingredient, or one that is retired or merged.</summary>
    public const string MergeInvalid = "catalog.ingredient.merge.invalid";

    // --- The managed taxonomy (AD-04, RP.4.5) ----------------------------------------------------------------

    /// <summary>A term's facet, key, names or landing copy, or the list's own filters, are not what they may be.</summary>
    public const string TermInvalid = "catalog.taxonomy_term.invalid";

    /// <summary>No taxonomy term has that id.</summary>
    public const string TermNotFound = "catalog.taxonomy_term.not_found";

    /// <summary>
    /// The change was made from a version of the term that is no longer the latest. Nothing was written; read again,
    /// and the screen keeps what the editor typed.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string TermStale = "catalog.taxonomy_term.stale.conflict";

    /// <summary>
    /// The facet already has, or once had, a term with that key. A key is an address for good — a retired term's
    /// hub may come back and a merged one's redirects — so it is never used twice.
    /// </summary>
    public const string TermKeyTaken = "catalog.taxonomy_term.key_taken.conflict";

    /// <summary>
    /// Another offered term of the facet already has that name, so a person choosing between them could not tell
    /// which is which. A state conflict: use another name, or merge the two.
    /// </summary>
    public const string TermNameTaken = "catalog.taxonomy_term.name_taken.conflict";

    /// <summary>The term has been merged into another and stands for it; it is no longer changed itself.</summary>
    public const string TermMerged = "catalog.taxonomy_term.merged.conflict";

    /// <summary>The merge names itself, an unknown term, one of another facet, or one that is not offered.</summary>
    public const string TermMergeInvalid = "catalog.taxonomy_term.merge.invalid";
}
