using PantryCooks.BuildingBlocks.Text;
namespace PantryCooks.Catalog.Domain.Managers.Ingredients;

// Domain records: what Business and the DataLayer pass between them. Never EF entities, never HTTP shapes.

internal sealed record TermRecord(string Locale, string Singular, string? Plural);

internal sealed record AllergenFlagRecord(string AllergenKey, string Status, string Source, string Citation);

/// <summary>An answer about one diet: suitable or not, and what it rests on (RP.1.9).</summary>
internal sealed record DietAnswerRecord(string DietKey, string Status, string Source, string Citation);

internal sealed record DensityRecord(decimal Grams, decimal Amount, string UnitKey, decimal GramsPerMillilitre, string Citation);

internal sealed record NutritionLinkRecord(string Source, string ExternalId);

/// <summary>A word the lookup recognises, in its matching form, and what it is to its ingredient.</summary>
internal sealed record LookupKeyRecord(string Locale, string Normalized, string Kind, string Text);

/// <summary>
/// A valid ingredient, ready to store: what an editor's save, a merge or the starter catalogue writes. Its
/// <see cref="LookupKeys"/> are derived from the names and synonyms, one per matching form.
/// </summary>
internal sealed record IngredientDraft(
    string? AisleKey,
    IReadOnlyList<TermRecord> Names,
    IReadOnlyList<TermRecord> Synonyms,
    IReadOnlyList<AllergenFlagRecord> Allergens,
    DensityRecord? Density,
    IReadOnlyList<NutritionLinkRecord> Nutrition,
    IReadOnlyList<DietAnswerRecord>? Diets = null,
    string? Measure = null)
{
    public IReadOnlyList<LookupKeyRecord> LookupKeys { get; } = LookupKeysFor(Names, Synonyms);

    /// <summary>The diet answers (RP.1.9); none when the draft names none.</summary>
    public IReadOnlyList<DietAnswerRecord> DietAnswers => Diets ?? [];

    /// <summary>
    /// One key per locale and matching form. Where two of the ingredient's own words share a form ("zucchini" and its
    /// plural "zucchini"), the stronger kind is kept: a name before its plural, before a synonym.
    /// </summary>
    public static IReadOnlyList<LookupKeyRecord> LookupKeysFor(IEnumerable<TermRecord> names, IEnumerable<TermRecord> synonyms)
    {
        var candidates = new List<LookupKeyRecord>();

        void Add(string locale, string? text, string kind)
        {
            if (!string.IsNullOrWhiteSpace(text) && MatchingForm.Normalize(text) is { Length: > 0 } normalized)
            {
                candidates.Add(new LookupKeyRecord(locale, normalized, kind, text));
            }
        }

        foreach (var name in names)
        {
            Add(name.Locale, name.Singular, LookupKinds.Name);
            Add(name.Locale, name.Plural, LookupKinds.NamePlural);
        }

        foreach (var synonym in synonyms)
        {
            Add(synonym.Locale, synonym.Singular, LookupKinds.Synonym);
            Add(synonym.Locale, synonym.Plural, LookupKinds.SynonymPlural);
        }

        return
        [
            .. candidates
                .GroupBy(key => (key.Locale, key.Normalized))
                .Select(group => group.OrderBy(key => LookupKinds.Rank(key.Kind)).First()),
        ];
    }
}

/// <summary>An ingredient as stored.</summary>
internal sealed record IngredientRecord(
    Guid Id,
    string Key,
    string Status,
    Guid? MergedIntoId,
    string? AisleKey,
    int Version,
    IReadOnlyList<TermRecord> Names,
    IReadOnlyList<TermRecord> Synonyms,
    IReadOnlyList<AllergenFlagRecord> Allergens,
    DensityRecord? Density,
    IReadOnlyList<NutritionLinkRecord> Nutrition,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DietAnswerRecord>? Diets = null,
    string? Measure = null)
{
    /// <summary>The diet answers (RP.1.9).</summary>
    public IReadOnlyList<DietAnswerRecord> DietAnswers => Diets ?? [];

    public IngredientDraft ToDraft() => new(AisleKey, Names, Synonyms, Allergens, Density, Nutrition, DietAnswers, Measure);

    /// <summary>The ingredient as an editor's request would send it back, to be held to the rules again.</summary>
    public IngredientInput ToInput() => new(
        [.. Names.Select(name => new IngredientTermViewModel(name.Locale, name.Singular, name.Plural))],
        [.. Synonyms.Select(synonym => new IngredientTermViewModel(synonym.Locale, synonym.Singular, synonym.Plural))],
        AisleKey,
        Density is { } density ? new DensityViewModel(density.Grams, density.Amount, density.UnitKey, density.Citation) : null,
        [.. Allergens.Select(flag => new AllergenFlagViewModel(flag.AllergenKey, flag.Status, flag.Source, flag.Citation))],
        [.. Nutrition.Select(link => new NutritionLinkViewModel(link.Source, link.ExternalId))],
        [.. DietAnswers.Select(answer => new DietAnswerViewModel(answer.DietKey, answer.Status, answer.Source, answer.Citation))],
        Measure);

    /// <summary>The name in <paramref name="locale"/>, or in the default locale when it has none there.</summary>
    public TermRecord NameIn(string locale) =>
        Names.FirstOrDefault(name => name.Locale == locale)
        ?? Names.FirstOrDefault(name => name.Locale == Reference.CatalogVocabulary.DefaultLocale)
        ?? Names[0];
}

/// <summary>A word the lookup found, with its ingredient's name in the locale asked for.</summary>
internal sealed record LookupHitRecord(
    Guid IngredientId, string Key, string Status, string Kind, string Text, string Normalized, string Name, string? Plural);

/// <summary>
/// An ingredient as another service is told about it (RP.1.8, PC-141): its identity and every word that means it, in
/// the shape <c>Catalog.IngredientChanged.v1</c> carries.
/// </summary>
internal sealed record IngredientForServicesRecord(
    Guid Id,
    string Key,
    string Status,
    Guid? MergedIntoId,
    int Version,
    IReadOnlyList<TermRecord> Names,
    IReadOnlyList<LookupKeyRecord> Words,
    IReadOnlyList<(string Allergen, string Status)> Allergens,
    IReadOnlyList<(string Diet, string Status)> Diets,
    DensityRecord? Density = null,
    string? Measure = null,
    string? AisleKey = null);

/// <summary>A row of the editors' list.</summary>
internal sealed record IngredientSummaryRecord(Guid Id, string Key, string Name, string Status, string? AisleKey, DateTimeOffset UpdatedAt);

/// <summary>Another ingredient's word that a save or merge would have taken.</summary>
internal sealed record TakenTermRecord(string Locale, string Normalized, string Text, string OwnerKey, string OwnerName);

/// <summary>How a write to an ingredient ended.</summary>
internal enum IngredientWriteStatus
{
    Saved,
    NotFound,
    Stale,
    Merged,
    KeyTaken,
    TermTaken,
}

internal sealed record IngredientWriteResult(IngredientWriteStatus Status, IngredientRecord? Ingredient = null, IReadOnlyList<TakenTermRecord>? TakenTerms = null)
{
    public static IngredientWriteResult Of(IngredientWriteStatus status) => new(status);
}

/// <summary>How loading the starter catalogue ended.</summary>
internal sealed record StarterImportResult(bool AlreadyApplied, int Added, int Skipped);
