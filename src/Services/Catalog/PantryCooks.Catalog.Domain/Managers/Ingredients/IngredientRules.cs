using PantryCooks.BuildingBlocks.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Domain.Managers.Ingredients;

/// <summary>An ingredient's fields as given, from an editor's request or a starter entry, before they are checked.</summary>
internal sealed record IngredientInput(
    IReadOnlyList<IngredientTermViewModel?>? Names,
    IReadOnlyList<IngredientTermViewModel?>? Synonyms,
    string? Aisle,
    DensityViewModel? Density,
    IReadOnlyList<AllergenFlagViewModel?>? Allergens,
    IReadOnlyList<NutritionLinkViewModel?>? Nutrition);

/// <summary>
/// What a valid ingredient is (RP.0.9): the rules every write — an editor's create or save, and the starter catalogue —
/// is held to, so nothing reaches the catalogue by a path that checks less. A refusal names the field and the rule.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A name in the default locale, at most one per supported locale; synonyms in supported locales only.</item>
/// <item>Every word has at least one letter or digit, and no control or format characters.</item>
/// <item>An aisle, an allergen, a unit and a nutrition source are known keys.</item>
/// <item><b>No allergen without a source</b>: every flag says contains or does-not-contain, where it comes from and
/// what it rests on.</item>
/// <item>A density is grams for an amount of a <i>volume</i> unit, with a citation; the server works out grams per
/// millilitre and refuses a figure no food has.</item>
/// </list>
/// </remarks>
internal static partial class IngredientRules
{
    public const int MaxSynonymsPerLocale = 60;
    public const int MaxDensityGrams = 100_000;
    public const int MaxDensityAmount = 10_000;
    public const int QueryMaxLength = IngredientLimits.TermMaxLength;

    /// <summary>The plausible range of a food's density: dried herbs at the bottom, syrups near the top.</summary>
    public const decimal MinGramsPerMillilitre = 0.01m;
    public const decimal MaxGramsPerMillilitre = 5m;

    public static bool IsValidKey(string? key) =>
        key is { Length: >= 2 and <= IngredientLimits.KeyMaxLength } && KeyPattern().IsMatch(key);

    /// <summary>Checks <paramref name="input"/>; the draft to store, or the field errors.</summary>
    public static IngredientDraft? Check(IngredientInput input, IReadOnlyList<string> locales, List<(string Field, string Message)> errors)
    {
        var names = Terms(input.Names, "names", locales, errors, isName: true);
        var synonyms = Terms(input.Synonyms, "synonyms", locales, errors, isName: false);

        string? aisle = null;
        if (!string.IsNullOrWhiteSpace(input.Aisle))
        {
            aisle = input.Aisle.Trim();
            if (CatalogVocabulary.Aisle(aisle) is null)
            {
                errors.Add(("aisle", "Choose an aisle from the list."));
            }
        }

        var density = Density(input.Density, errors);
        var allergens = Allergens(input.Allergens, errors);
        var nutrition = Nutrition(input.Nutrition, errors);

        return errors.Count > 0 ? null : new IngredientDraft(aisle, names, synonyms, allergens, density, nutrition);
    }

    private static List<TermRecord> Terms(
        IReadOnlyList<IngredientTermViewModel?>? given, string field, IReadOnlyList<string> locales,
        List<(string, string)> errors, bool isName)
    {
        if (given is null)
        {
            errors.Add((field, isName ? "Give the ingredient a name." : "List its synonyms, or none."));
            return [];
        }

        var terms = new List<TermRecord>();
        for (var index = 0; index < given.Count; index++)
        {
            var path = $"{field}[{index}]";
            var term = given[index];
            var locale = term?.Locale?.Trim() ?? string.Empty;
            if (!locales.Contains(locale, StringComparer.Ordinal))
            {
                errors.Add(($"{path}.locale", $"Use one of the catalogue's languages: {string.Join(", ", locales)}."));
                continue;
            }

            var singular = Word(term?.Singular, $"{path}.singular", required: true, errors);
            var plural = Word(term?.Plural, $"{path}.plural", required: false, errors);
            if (singular is not null)
            {
                terms.Add(new TermRecord(locale, singular, plural));
            }
        }

        if (isName)
        {
            if (terms.GroupBy(term => term.Locale).FirstOrDefault(group => group.Count() > 1) is { } twice)
            {
                errors.Add((field, $"Give one name in {twice.Key}; put the others in synonyms."));
            }

            if (!given.Any(term => term?.Locale?.Trim() == CatalogVocabulary.DefaultLocale))
            {
                errors.Add((field, $"Give the ingredient a name in {CatalogVocabulary.DefaultLocale}."));
            }
        }
        else if (terms.GroupBy(term => term.Locale).FirstOrDefault(group => group.Count() > MaxSynonymsPerLocale) is { } many)
        {
            errors.Add((field, $"List at most {MaxSynonymsPerLocale} synonyms in {many.Key}."));
        }

        return terms;
    }

    private static string? Word(string? given, string field, bool required, List<(string, string)> errors)
    {
        var word = given?.Trim() ?? string.Empty;
        if (word.Length == 0)
        {
            if (required)
            {
                errors.Add((field, "Enter the word."));
            }

            return null;
        }

        if (word.Length > IngredientLimits.TermMaxLength)
        {
            errors.Add((field, $"Keep it to {IngredientLimits.TermMaxLength} characters."));
            return null;
        }

        if (word.Any(character => char.IsControl(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format))
        {
            errors.Add((field, "Use letters, numbers and ordinary punctuation."));
            return null;
        }

        if (MatchingForm.Normalize(word).Length == 0)
        {
            errors.Add((field, "Use at least one letter or number."));
            return null;
        }

        return word;
    }

    private static DensityRecord? Density(DensityViewModel? given, List<(string, string)> errors)
    {
        if (given is null)
        {
            return null;
        }

        var before = errors.Count;
        if (given.Grams is not { } grams || grams <= 0 || grams > MaxDensityGrams)
        {
            errors.Add(("density.grams", $"Enter the weight in grams, more than 0 and at most {MaxDensityGrams:N0}."));
            grams = 0;
        }

        if (given.Amount is not { } amount || amount <= 0 || amount > MaxDensityAmount)
        {
            errors.Add(("density.amount", $"Enter the amount, more than 0 and at most {MaxDensityAmount:N0}."));
            amount = 0;
        }

        var unit = CatalogVocabulary.Unit(given.Unit?.Trim() ?? string.Empty);
        if (unit is not { Dimension: UnitDimensions.Volume, BaseAmount: not null })
        {
            errors.Add(("density.unit", "Choose a volume unit, such as cup or milliliter."));
        }

        var citation = Citation(given.Citation, "density.citation", "Say where the figure comes from.", errors);
        if (errors.Count > before)
        {
            return null;
        }

        var gramsPerMillilitre = decimal.Round(grams / (amount * unit!.BaseAmount!.Value), 6, MidpointRounding.ToEven);
        if (gramsPerMillilitre is < MinGramsPerMillilitre or > MaxGramsPerMillilitre)
        {
            errors.Add(("density", $"That is {gramsPerMillilitre.ToString("0.######", CultureInfo.InvariantCulture)} g per ml, which no food weighs. Check the amount and unit."));
            return null;
        }

        return new DensityRecord(grams, amount, unit.Key, gramsPerMillilitre, citation!);
    }

    private static List<AllergenFlagRecord> Allergens(IReadOnlyList<AllergenFlagViewModel?>? given, List<(string, string)> errors)
    {
        if (given is null)
        {
            errors.Add(("allergens", "List what is known about its allergens, or nothing."));
            return [];
        }

        var flags = new List<AllergenFlagRecord>();
        for (var index = 0; index < given.Count; index++)
        {
            var path = $"allergens[{index}]";
            var flag = given[index];
            var before = errors.Count;

            var key = flag?.Allergen?.Trim() ?? string.Empty;
            if (CatalogVocabulary.Allergen(key) is null)
            {
                errors.Add(($"{path}.allergen", "Choose one of the nine major food allergens."));
            }
            else if (flags.Any(existing => existing.AllergenKey == key))
            {
                errors.Add(($"{path}.allergen", "Each allergen is listed once."));
            }

            var status = flag?.Status?.Trim() ?? string.Empty;
            if (!AllergenStatuses.Stored.Contains(status, StringComparer.Ordinal))
            {
                errors.Add(($"{path}.status", "Say whether it contains the allergen or does not."));
            }

            var source = flag?.Source?.Trim() ?? string.Empty;
            if (!AllergenSources.All.Contains(source, StringComparer.Ordinal))
            {
                errors.Add(($"{path}.source", "Say where this comes from: an allergen is never recorded without a source."));
            }

            // The law names what a food is made from; it cannot say a food is free of an allergen. Absence rests on a
            // person's review.
            if (status == AllergenStatuses.DoesNotContain && source == AllergenSources.RegulatoryList)
            {
                errors.Add(($"{path}.source", "Say who reviewed it: the law can say a food contains an allergen, never that it does not."));
            }

            var citation = Citation(flag?.Citation, $"{path}.citation",
                "Say what this rests on: an allergen is never recorded without a source.", errors);

            if (errors.Count == before)
            {
                flags.Add(new AllergenFlagRecord(key, status, source, citation!));
            }
        }

        return [.. flags.OrderBy(flag => IndexOf(CatalogVocabulary.Allergens, flag.AllergenKey))];
    }

    private static List<NutritionLinkRecord> Nutrition(IReadOnlyList<NutritionLinkViewModel?>? given, List<(string, string)> errors)
    {
        if (given is null)
        {
            errors.Add(("nutrition", "List its nutrition links, or none."));
            return [];
        }

        var links = new List<NutritionLinkRecord>();
        for (var index = 0; index < given.Count; index++)
        {
            var path = $"nutrition[{index}]";
            var source = given[index]?.Source?.Trim() ?? string.Empty;
            var externalId = given[index]?.ExternalId?.Trim() ?? string.Empty;

            if (CatalogVocabulary.NutritionSource(source) is null)
            {
                errors.Add(($"{path}.source", "Choose a nutrition source from the list."));
                continue;
            }

            if (links.Any(link => link.Source == source))
            {
                errors.Add(($"{path}.source", "Link each source once."));
                continue;
            }

            if (externalId.Length is 0 or > IngredientLimits.ExternalIdMaxLength
                || (source == "usda-fdc" && !externalId.All(char.IsAsciiDigit)))
            {
                errors.Add(($"{path}.externalId", source == "usda-fdc"
                    ? "Enter the FoodData Central id: digits only."
                    : $"Enter the source's id, at most {IngredientLimits.ExternalIdMaxLength} characters."));
                continue;
            }

            links.Add(new NutritionLinkRecord(source, externalId));
        }

        return links;
    }

    private static string? Citation(string? given, string field, string missing, List<(string, string)> errors)
    {
        var citation = given?.Trim() ?? string.Empty;
        if (citation.Length == 0)
        {
            errors.Add((field, missing));
            return null;
        }

        if (citation.Length > IngredientLimits.CitationMaxLength)
        {
            errors.Add((field, $"Keep it to {IngredientLimits.CitationMaxLength} characters."));
            return null;
        }

        if (citation.Any(character => char.IsControl(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format))
        {
            errors.Add((field, "Use letters, numbers and ordinary punctuation."));
            return null;
        }

        return citation;
    }

    private static int IndexOf(IReadOnlyList<ReferenceTerm> terms, string key)
    {
        for (var index = 0; index < terms.Count; index++)
        {
            if (terms[index].Key == key)
            {
                return index;
            }
        }

        return int.MaxValue;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
