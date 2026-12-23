using PantryCooks.BuildingBlocks.Text;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Domain.Business;

/// <summary>
/// The public reads (RP.0.9): what a word means, what a cook might be typing, an ingredient by key, and the reference
/// vocabularies. The lookup rules, in order:
/// </summary>
/// <remarks>
/// <list type="number">
/// <item>The word is put in its matching form (<see cref="MatchingForm"/>): case and accents ignored, punctuation
/// spaced.</item>
/// <item>An active ingredient's name or stored plural, or a synonym or its stored plural, with exactly that form.</item>
/// <item>Only if nothing knows the word: the fixed English plural rules, and only a result that is exactly a known
/// word. A retired ingredient's word is reserved, so it matches nothing and is not inflected either.</item>
/// <item>Otherwise no match. The catalogue never offers a nearest match: an unknown ingredient stays unknown, so a
/// person — or RP.1.8's low-confidence queue — decides.</item>
/// </list>
/// </remarks>
internal interface ICatalogLookupBusiness
{
    Task<OperationResult<IngredientLookupServiceModel>> LookupAsync(string? query, string? locale, CancellationToken cancellationToken);

    Task<OperationResult<IngredientSuggestionsServiceModel>> SuggestAsync(string? query, string? locale, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<IngredientServiceModel>> GetAsync(string key, string? locale, CancellationToken cancellationToken);

    OperationResult<CatalogReferenceServiceModel> Reference(string? locale);

    /// <summary>
    /// One page of every ingredient in every state, for another service's projection (RP.1.8, PC-141). Platform
    /// reference data: nothing a calling service may not see.
    /// </summary>
    Task<IngredientsPageV1> PageForServicesAsync(string? afterKey, CancellationToken cancellationToken);

    /// <summary>Every aisle, in the catalogue's order, for another service's projection (RP.5.4).</summary>
    AislesV1 AislesForServices();
}

internal sealed class CatalogLookupBusiness(IIngredientDataLayer data, IOptions<CatalogOptions> options) : ICatalogLookupBusiness
{
    public const int DefaultSuggestions = 10;
    public const int MaxSuggestions = 20;

    /// <summary>How many candidate words a suggestion reads before ranking: enough for every ingredient's few words.</summary>
    private const int SuggestionCandidates = 200;

    public async Task<IngredientsPageV1> PageForServicesAsync(string? afterKey, CancellationToken cancellationToken)
    {
        var take = CatalogInternalRoutes.MaxIngredientsPage;
        var rows = await data.ListForServicesAsync(
            string.IsNullOrWhiteSpace(afterKey) ? null : afterKey.Trim(), take + 1, cancellationToken).ConfigureAwait(false);

        var page = rows.Take(take).Select(row => new IngredientV1(
            row.Id,
            row.Key,
            row.Status,
            row.Status == IngredientStatuses.Merged ? row.MergedIntoId : null,
            row.Version,
            [.. row.Names.Select(name => new IngredientNameV1(name.Locale, name.Singular, name.Plural))],

            // As the event says it (IngredientEvents): a merged ingredient's words went to its survivor.
            row.Status == IngredientStatuses.Merged
                ? []
                : [.. row.Words.Select(word => new IngredientWordV1(word.Locale, word.Normalized, word.Kind))],
            row.Status == IngredientStatuses.Merged ? [] : [.. row.Allergens.Select(flag => new IngredientAllergenV1(flag.Allergen, flag.Status))],
            row.Status == IngredientStatuses.Merged ? [] : [.. row.Diets.Select(answer => new IngredientDietV1(answer.Diet, answer.Status))],

            // As the event says it (IngredientEvents, RP.2.2).
            row.Status == IngredientStatuses.Merged
                ? new IngredientMeasuresV1(null, null)
                : new IngredientMeasuresV1(
                    row.Density is { } density
                        ? new IngredientDensityV1(density.Grams, density.Amount, density.UnitKey, density.GramsPerMillilitre)
                        : null,
                    row.Measure),
            row.Status == IngredientStatuses.Merged ? null : row.AisleKey)).ToList();

        return new IngredientsPageV1(page, rows.Count > take ? page[^1].Key : null);
    }

    public AislesV1 AislesForServices() => new(
        [.. CatalogVocabulary.Aisles.Select((aisle, position) =>
            new AisleV1(aisle.Key, aisle.LabelFor(CatalogVocabulary.DefaultLocale).Name, position))]);

    public async Task<OperationResult<IngredientLookupServiceModel>> LookupAsync(
        string? query, string? locale, CancellationToken cancellationToken)
    {
        var errors = new List<(string, string)>();
        var resolvedLocale = Locale(locale, errors);
        var normalized = Query(query, errors);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var exact = (await data.FindWordsAsync(resolvedLocale, [normalized], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (exact is not null)
        {
            return new IngredientLookupServiceModel(query!.Trim(), resolvedLocale,
                exact.Status == IngredientStatuses.Active ? IngredientMapping.ToMatch(exact) : null);
        }

        var candidates = MatchingForm.SingularCandidates(normalized, resolvedLocale);
        var hits = await data.FindWordsAsync(resolvedLocale, candidates, cancellationToken).ConfigureAwait(false);
        var inflected = candidates
            .Select(candidate => hits.FirstOrDefault(hit => hit.Normalized == candidate && hit.Status == IngredientStatuses.Active))
            .FirstOrDefault(hit => hit is not null);

        return new IngredientLookupServiceModel(query!.Trim(), resolvedLocale,
            inflected is null ? null : IngredientMapping.ToMatch(inflected, LookupKinds.Inflection));
    }

    public async Task<OperationResult<IngredientSuggestionsServiceModel>> SuggestAsync(
        string? query, string? locale, int? limit, CancellationToken cancellationToken)
    {
        var errors = new List<(string, string)>();
        var resolvedLocale = Locale(locale, errors);
        var normalized = Query(query, errors);
        if (limit is < 1 or > MaxSuggestions)
        {
            errors.Add(("limit", $"Ask for between 1 and {MaxSuggestions}."));
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var hits = await data.SuggestAsync(resolvedLocale, normalized, SuggestionCandidates, cancellationToken).ConfigureAwait(false);

        // Best first: the word itself, then words that start with it, then a later word that does; a name before a
        // synonym; shorter before longer. One entry per ingredient, under its best word.
        var items = hits
            .OrderBy(hit => hit.Normalized == normalized ? 0 : hit.Normalized.StartsWith(normalized, StringComparison.Ordinal) ? 1 : 2)
            .ThenBy(hit => LookupKinds.Rank(hit.Kind))
            .ThenBy(hit => hit.Normalized.Length)
            .ThenBy(hit => hit.Normalized, StringComparer.Ordinal)
            .DistinctBy(hit => hit.IngredientId)
            .Take(limit ?? DefaultSuggestions)
            .Select(hit => IngredientMapping.ToMatch(hit))
            .ToList();

        return new IngredientSuggestionsServiceModel(query!.Trim(), resolvedLocale, items);
    }

    public async Task<OperationResult<IngredientServiceModel>> GetAsync(string key, string? locale, CancellationToken cancellationToken)
    {
        var errors = new List<(string, string)>();
        var resolvedLocale = Locale(locale, errors);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        if (!IngredientRules.IsValidKey(key) || await data.FindByKeyAsync(key, cancellationToken).ConfigureAwait(false) is not { } record)
        {
            return NotFound();
        }

        // A merged ingredient answers as the one it was merged into, which is never itself merged (no chains).
        if (record.Status == IngredientStatuses.Merged)
        {
            return record.MergedIntoId is { } survivorId && await data.FindAsync(survivorId, cancellationToken).ConfigureAwait(false) is { } survivor
                ? IngredientMapping.ToPublic(survivor, resolvedLocale, redirectedFromKey: record.Key)
                : NotFound();
        }

        return IngredientMapping.ToPublic(record, resolvedLocale, redirectedFromKey: null);
    }

    public OperationResult<CatalogReferenceServiceModel> Reference(string? locale)
    {
        var errors = new List<(string, string)>();
        var resolvedLocale = Locale(locale, errors);
        return errors.Count > 0 ? Invalid(errors) : IngredientMapping.Reference(resolvedLocale, options.Value.SupportedLocales);
    }

    private string Locale(string? given, List<(string, string)> errors)
    {
        if (string.IsNullOrWhiteSpace(given))
        {
            return CatalogVocabulary.DefaultLocale;
        }

        var locale = options.Value.SupportedLocales.FirstOrDefault(supported => string.Equals(supported, given.Trim(), StringComparison.OrdinalIgnoreCase));
        if (locale is null)
        {
            errors.Add(("locale", $"Use one of the catalogue's languages: {string.Join(", ", options.Value.SupportedLocales)}."));
            return CatalogVocabulary.DefaultLocale;
        }

        return locale;
    }

    private static string Query(string? query, List<(string, string)> errors)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            errors.Add(("q", "Type an ingredient."));
            return string.Empty;
        }

        if (query.Trim().Length > IngredientRules.QueryMaxLength)
        {
            errors.Add(("q", $"Keep it to {IngredientRules.QueryMaxLength} characters."));
            return string.Empty;
        }

        var normalized = MatchingForm.Normalize(query);
        if (normalized.Length == 0)
        {
            errors.Add(("q", "Use at least one letter or number."));
        }

        return normalized;
    }

    private static OperationError NotFound() =>
        OperationError.Of(CatalogErrorCodes.IngredientNotFound, "There is no ingredient with that key.");

    private static OperationError Invalid(IEnumerable<(string Field, string Message)> errors) =>
        new(CatalogErrorCodes.LookupInvalid, "Check the highlighted fields.", errors
            .GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
}
