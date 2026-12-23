using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain.Business;

/// <summary>
/// The managed taxonomy (RP.1.6, RC-06): what a recipe may be described by, the read every other service's
/// projection is filled from, and the starter terms. Every rule about what a term may be lives here.
/// </summary>
internal interface ITaxonomyBusiness
{
    /// <summary>The offered terms of one facet, or of every facet, in a locale the catalogue serves.</summary>
    Task<OperationResult<TaxonomyServiceModel>> OfferedAsync(string? facet, string? locale, CancellationToken cancellationToken);

    /// <summary>Every term in every state, for a service filling its projection.</summary>
    Task<TaxonomyTermsV1> AllAsync(CancellationToken cancellationToken);

    Task<TaxonomyImportResult> ImportStarterAsync(
        string version, IReadOnlyList<StarterTerm> terms, CancellationToken cancellationToken);
}

internal sealed class TaxonomyBusiness(
    ITaxonomyDataLayer taxonomy, IOptions<CatalogOptions> options, IClock clock, ILogger<TaxonomyBusiness> logger) : ITaxonomyBusiness
{
    public async Task<OperationResult<TaxonomyServiceModel>> OfferedAsync(
        string? facet, string? locale, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();

        IReadOnlyList<string> facets = TaxonomyFacets.All;
        if (!string.IsNullOrWhiteSpace(facet))
        {
            var known = TaxonomyFacets.All.FirstOrDefault(candidate => string.Equals(candidate, facet.Trim(), StringComparison.Ordinal));
            if (known is null)
            {
                errors.Add(("facet", $"Choose one of: {string.Join(", ", TaxonomyFacets.All)}."));
            }
            else
            {
                facets = [known];
            }
        }

        var resolvedLocale = CatalogVocabulary.DefaultLocale;
        if (!string.IsNullOrWhiteSpace(locale))
        {
            var served = options.Value.SupportedLocales.FirstOrDefault(
                supported => string.Equals(supported, locale.Trim(), StringComparison.OrdinalIgnoreCase));

            if (served is null)
            {
                errors.Add(("locale", $"Use one of the catalogue's languages: {string.Join(", ", options.Value.SupportedLocales)}."));
            }
            else
            {
                resolvedLocale = served;
            }
        }

        if (errors.Count > 0)
        {
            return new OperationError(CatalogErrorCodes.LookupInvalid, "Check the highlighted fields.", errors
                .GroupBy(error => error.Field, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
        }

        var offered = await taxonomy
            .ListOfferedAsync(facets, resolvedLocale, CatalogVocabulary.DefaultLocale, cancellationToken)
            .ConfigureAwait(false);

        // By name in the locale asked for, which is how a picker is read; the key breaks a tie so the order is stable.
        var comparer = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo(resolvedLocale), ignoreCase: true);

        return new TaxonomyServiceModel(
            resolvedLocale,
            [
                .. facets.Select(each => new TaxonomyFacetServiceModel(
                    each,
                    [
                        .. offered
                            .Where(term => term.Facet == each)
                            .OrderBy(term => term.Name, comparer)
                            .ThenBy(term => term.Key, StringComparer.Ordinal)
                            .Select(term => new TaxonomyTermServiceModel(term.Key, term.Name)),
                    ])),
            ]);
    }

    public async Task<TaxonomyTermsV1> AllAsync(CancellationToken cancellationToken)
    {
        var terms = await taxonomy.ListAllAsync(cancellationToken).ConfigureAwait(false);

        return new TaxonomyTermsV1(
        [
            .. terms.Select(term => new TaxonomyTermV1(
                term.Id,
                term.Facet,
                term.Key,
                term.State,
                term.Version,
                [
                    .. term.Names.Select(name => new TaxonomyTermNameV1(
                        name.Locale, name.Name, name.Lede, name.Paragraphs.Count == 0 ? null : name.Paragraphs)),
                ],
                term.MergedIntoId)),
        ]);
    }

    public async Task<TaxonomyImportResult> ImportStarterAsync(
        string version, IReadOnlyList<StarterTerm> terms, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var now = clock.UtcNow;
        var drafts = new List<TaxonomyTermDraft>();
        var refused = 0;

        foreach (var term in terms)
        {
            // Held to the rule every term is held to, so nothing reaches the taxonomy by a path that checks less.
            if (Problem(term) is { } problem)
            {
                refused++;
                logger.LogWarning("Starter term {Facet}/{TermKey} was refused: {Problem}", term.Facet, term.Key, problem);
                continue;
            }

            drafts.Add(new TaxonomyTermDraft(
                Guid.CreateVersion7(now),
                term.Facet,
                term.Key,
                [new TaxonomyNameRecord(CatalogVocabulary.DefaultLocale, term.Name.Trim())]));
        }

        var result = await taxonomy.ImportStarterAsync(version, drafts, now, cancellationToken).ConfigureAwait(false);
        if (result.AlreadyApplied)
        {
            logger.LogInformation("Starter taxonomy {Version} is already loaded.", version);
            return result;
        }

        logger.LogInformation(
            "Loaded starter taxonomy {Version}: {Added} added, {Skipped} left to editors' terms, {Refused} refused.",
            version, result.Added, result.Skipped, refused);
        return result with { Skipped = result.Skipped + refused };
    }

    /// <summary>What is wrong with a term, or null: a facet on the list, a well-formed key, and a name of a sensible length.</summary>
    internal static string? Problem(StarterTerm term)
    {
        if (!TaxonomyFacets.All.Contains(term.Facet, StringComparer.Ordinal))
        {
            return "not a facet";
        }

        if (!IngredientRules.IsValidKey(term.Key) || term.Key.Length > TaxonomyLimits.KeyMaxLength)
        {
            return "not a key";
        }

        return string.IsNullOrWhiteSpace(term.Name) || term.Name.Trim().Length > TaxonomyLimits.NameMaxLength
            ? "no name, or a name too long"
            : null;
    }
}
