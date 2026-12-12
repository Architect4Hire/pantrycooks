using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Domain.Managers.Ingredients;

/// <summary>From domain records to the models the API returns.</summary>
internal static class IngredientMapping
{
    /// <summary>
    /// The public view in one locale: the name there (or the default locale's), its synonyms there, and all nine major
    /// food allergens, each one with no flag said as <c>not-confirmed</c> rather than left out.
    /// </summary>
    public static IngredientServiceModel ToPublic(IngredientRecord record, string locale, string? redirectedFromKey)
    {
        var name = record.NameIn(locale);
        var aisle = record.AisleKey is { } aisleKey && CatalogVocabulary.Aisle(aisleKey) is { } aisleTerm
            ? new VocabularyTermServiceModel(aisleTerm.Key, aisleTerm.LabelFor(locale).Name)
            : null;

        return new IngredientServiceModel(
            record.Id,
            record.Key,
            record.Status,
            locale,
            name.Singular,
            name.Plural,
            [.. record.Synonyms.Where(synonym => synonym.Locale == name.Locale).Select(synonym => new TermServiceModel(synonym.Singular, synonym.Plural))],
            aisle,
            record.Density is { } density
                ? new DensityServiceModel(density.GramsPerMillilitre, density.Grams, density.Amount, density.UnitKey, density.Citation)
                : null,
            [
                .. CatalogVocabulary.Allergens.Select(allergen =>
                    record.Allergens.FirstOrDefault(flag => flag.AllergenKey == allergen.Key) is { } flag
                        ? new AllergenStatusServiceModel(allergen.Key, allergen.LabelFor(locale).Name, flag.Status, flag.Source, flag.Citation)
                        : new AllergenStatusServiceModel(allergen.Key, allergen.LabelFor(locale).Name, AllergenStatuses.NotConfirmed, null, null)),
            ],
            [.. record.Nutrition.Select(link => new NutritionLinkServiceModel(link.Source, link.ExternalId))],
            redirectedFromKey,
            [
                .. DietStatuses.Answerable.Select(diet =>
                {
                    var name = CatalogVocabulary.Diets.Single(term => term.Key == diet).LabelFor(locale).Name;
                    return record.DietAnswers.FirstOrDefault(answer => answer.DietKey == diet) is { } answer
                        ? new DietStatusServiceModel(diet, name, answer.Status, answer.Source, answer.Citation)
                        : new DietStatusServiceModel(diet, name, DietStatuses.NotConfirmed, null, null);
                }),
            ],
            record.Measure);
    }

    /// <summary>The editors' view: every locale, the stored flags only, and the version to save against.</summary>
    public static AdminIngredientServiceModel ToAdmin(IngredientRecord record, MergedIntoServiceModel? mergedInto) => new(
        record.Id,
        record.Key,
        record.Status,
        record.Version,
        mergedInto,
        [.. record.Names.Select(name => new LocalizedTermServiceModel(name.Locale, name.Singular, name.Plural))],
        [.. record.Synonyms.Select(synonym => new LocalizedTermServiceModel(synonym.Locale, synonym.Singular, synonym.Plural))],
        record.AisleKey,
        record.Density is { } density
            ? new AdminDensityServiceModel(density.Grams, density.Amount, density.UnitKey, density.GramsPerMillilitre, density.Citation)
            : null,
        [.. record.Allergens.Select(flag => new AllergenFlagServiceModel(flag.AllergenKey, flag.Status, flag.Source, flag.Citation))],
        [.. record.Nutrition.Select(link => new NutritionLinkServiceModel(link.Source, link.ExternalId))],
        record.CreatedAt,
        record.UpdatedAt,
        [.. record.DietAnswers.Select(answer => new DietAnswerServiceModel(answer.DietKey, answer.Status, answer.Source, answer.Citation))],
        record.Measure);

    public static IngredientMatchServiceModel ToMatch(LookupHitRecord hit, string? matchedBy = null) =>
        new(hit.IngredientId, hit.Key, hit.Name, hit.Plural, matchedBy ?? hit.Kind, hit.Text);

    public static CatalogReferenceServiceModel Reference(string locale, IReadOnlyList<string> locales) => new(
        locale,
        locales,
        [.. CatalogVocabulary.Aisles.Select(term => new VocabularyTermServiceModel(term.Key, term.LabelFor(locale).Name))],
        [.. CatalogVocabulary.Allergens.Select(term => new VocabularyTermServiceModel(term.Key, term.LabelFor(locale).Name))],
        [.. CatalogVocabulary.Diets.Select(term => new VocabularyTermServiceModel(term.Key, term.LabelFor(locale).Name))],
        [
            .. CatalogVocabulary.Units.Select(unit =>
            {
                var label = unit.LabelFor(locale);
                return new UnitServiceModel(unit.Key, label.Name, label.Plural ?? label.Name, label.Abbreviation ?? label.Name, unit.Dimension, unit.System);
            }),
        ],
        [.. CatalogVocabulary.NutritionSources.Select(term => new VocabularyTermServiceModel(term.Key, term.LabelFor(locale).Name))],
        new CatalogLimitsServiceModel(
            IngredientLimits.KeyMaxLength,
            IngredientLimits.TermMaxLength,
            IngredientRules.MaxSynonymsPerLocale,
            IngredientLimits.CitationMaxLength,
            IngredientRules.QueryMaxLength));
}
