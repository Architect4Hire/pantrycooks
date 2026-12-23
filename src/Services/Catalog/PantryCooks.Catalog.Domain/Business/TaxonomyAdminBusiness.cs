using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain.Business;

/// <summary>
/// The taxonomy manager (AD-04, RP.4.5): the editors' create, rename, merge and retire over the managed terms a
/// recipe is described by, and the landing copy of the page that browses each one.
/// </summary>
/// <remarks>
/// <para>
/// <b>A term's facet and key never change.</b> The key is what an editor names it by on a recipe and what a hub's
/// URL is built from (RP.1.6), so a rename is the term's <em>words</em> — its name in a locale and its landing copy —
/// and never its address. A key chosen wrongly is put right by creating the term that should have been there and
/// merging the wrong one into it, which is the operation whose redirect the prompt's restriction asks for.
/// </para>
/// <para>
/// <b>There is no delete.</b> Catalog cannot see which recipes, searches or hubs point at a term, so a term in use is
/// retired or merged, exactly as an ingredient is (rp-0-9-ingredient-catalogue.md, PC-59). Retiring is reversible;
/// merging is not, because the references it rewrote can no longer be told from the survivor's own.
/// </para>
/// <para>
/// <b>Catalog knows nothing of hubs.</b> The landing copy is the term's, on any facet, and which facets have a page
/// that draws it is Search's own closed list (<c>HubKinds</c>). A term in a facet nothing browses may carry copy, and
/// nothing shows it until something does.
/// </para>
/// </remarks>
internal interface ITaxonomyAdminBusiness
{
    Task<OperationResult<AdminTaxonomyTermPageServiceModel>> ListAsync(
        string? facet, string? state, string? query, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> CreateAsync(
        CreateTaxonomyTermViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> SaveAsync(
        Guid id, SaveTaxonomyTermViewModel input, CancellationToken cancellationToken);

    /// <summary>Retires or reinstates the term: two actions, not one with a value, so the log reads as a list of what was done.</summary>
    Task<OperationResult<AdminTaxonomyTermServiceModel>> SetStateAsync(
        Guid id, TaxonomyTermStateViewModel input, string state, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> MergeAsync(
        Guid id, MergeTaxonomyTermViewModel input, CancellationToken cancellationToken);

    /// <summary>What the manager may name and how far it may go: the facets, the states, the locales and the lengths.</summary>
    TaxonomyReferenceServiceModel Reference();
}

internal sealed class TaxonomyAdminBusiness(
    ITaxonomyDataLayer data,
    IOptions<CatalogOptions> options,
    IClock clock,
    ILogger<TaxonomyAdminBusiness> logger) : ITaxonomyAdminBusiness
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;

    /// <summary>How long a word an editor may search the terms by.</summary>
    public const int QueryMaxLength = 80;

    private const string InvalidMessage = "Check the highlighted fields.";

    private const string StaleMessage =
        "Someone else changed this term since you opened it. Load it again, then make your change.";

    public async Task<OperationResult<AdminTaxonomyTermPageServiceModel>> ListAsync(
        string? facet, string? state, string? query, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();

        string? facetFilter = null;
        if (!string.IsNullOrWhiteSpace(facet))
        {
            facetFilter = TaxonomyFacets.All.FirstOrDefault(known => string.Equals(known, facet.Trim(), StringComparison.Ordinal));
            if (facetFilter is null)
            {
                errors.Add(("facet", $"Choose one of: {string.Join(", ", TaxonomyFacets.All)}."));
            }
        }

        // Active by default, as the ingredients' list is: the terms an editor is working with are the offered ones.
        string? stateFilter = TaxonomyTermStates.Active;
        if (!string.IsNullOrWhiteSpace(state))
        {
            stateFilter = state.Trim() switch
            {
                "all" => null,
                var known when TaxonomyTermStates.IsKnown(known) => known,
                _ => Error(errors, "state", $"Choose {string.Join(", ", TaxonomyTermStates.All)} or all."),
            };
        }

        (string Facet, string Key)? after = null;
        if (!string.IsNullOrEmpty(cursor))
        {
            after = DecodeCursor(cursor);
            if (after is null)
            {
                errors.Add(("cursor", "Start the list again."));
            }
        }

        if (limit is < 1 or > MaxPageSize)
        {
            errors.Add(("limit", $"Ask for between 1 and {MaxPageSize}."));
        }

        if (query?.Trim().Length > QueryMaxLength)
        {
            errors.Add(("q", $"Keep it to {QueryMaxLength} characters."));
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var pageSize = limit ?? DefaultPageSize;
        var trimmed = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        var rows = await data.ListForEditorsAsync(
                facetFilter, stateFilter, trimmed, after?.Facet, after?.Key, pageSize + 1,
                CatalogVocabulary.DefaultLocale, CatalogVocabulary.DefaultLocale, cancellationToken)
            .ConfigureAwait(false);

        var page = rows.Take(pageSize).ToList();
        return new AdminTaxonomyTermPageServiceModel(
            [
                .. page.Select(row => new AdminTaxonomyTermSummaryServiceModel(
                    row.Id, row.Facet, row.Key, row.Name, row.State, row.HasCopy, row.UpdatedAt)),
            ],
            rows.Count > pageSize ? EncodeCursor(page[^1].Facet, page[^1].Key) : null);
    }

    public async Task<OperationResult<AdminTaxonomyTermServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await data.FindAsync(id, cancellationToken).ConfigureAwait(false) is { } term
            ? await ToAdminAsync(term, cancellationToken).ConfigureAwait(false)
            : NotFound();

    public async Task<OperationResult<AdminTaxonomyTermServiceModel>> CreateAsync(
        CreateTaxonomyTermViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<(string Field, string Message)>();

        var facet = input.Facet?.Trim() ?? string.Empty;
        if (!TaxonomyFacets.All.Contains(facet, StringComparer.Ordinal))
        {
            errors.Add(("facet", $"Choose one of: {string.Join(", ", TaxonomyFacets.All)}."));
        }

        var key = input.Key?.Trim() ?? string.Empty;
        if (!IngredientRules.IsValidKey(key) || key.Length > TaxonomyLimits.KeyMaxLength)
        {
            errors.Add(("key",
                $"Use 2 to {TaxonomyLimits.KeyMaxLength} lower-case letters, digits and single hyphens, such as \"middle-eastern\". "
                + "A term's key is its address and never changes."));
        }

        var words = CheckWords(input.Words, errors);
        if (errors.Count > 0 || words is null)
        {
            return Invalid(errors);
        }

        var now = clock.UtcNow;
        var termId = Guid.CreateVersion7(now);
        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.TaxonomyTermCreated,
            AdminAuditSubject.Of(termId, $"{facet}/{key}"),
            To: TaxonomyTermStates.Active);

        var result = await data.CreateAsync(termId, facet, key, words, now, recorded, cancellationToken).ConfigureAwait(false);
        if (result.Status == TaxonomyWriteStatus.Saved)
        {
            logger.LogInformation("Created taxonomy term {Facet}/{TermKey}.", facet, key);
        }

        return await RespondAsync(result, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminTaxonomyTermServiceModel>> SaveAsync(
        Guid id, SaveTaxonomyTermViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<(string Field, string Message)>();
        if (input.Version is not { } version || version < 1)
        {
            errors.Add(("version", "Load the term again, then make your change."));
            version = 0;
        }

        var words = CheckWords(input.Words, errors);
        if (errors.Count > 0 || words is null)
        {
            return Invalid(errors);
        }

        // Read once for the audit row, which names the term by its key as well as its id (RP.3.1), so the log still
        // says which term after that term has been merged away.
        var current = await data.FindAsync(id, cancellationToken).ConfigureAwait(false);
        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.TaxonomyTermSaved,
            AdminAuditSubject.Of(id, Named(current)));

        var result = await data.SaveAsync(id, version, words, clock.UtcNow, recorded, cancellationToken).ConfigureAwait(false);
        if (result is { Status: TaxonomyWriteStatus.Saved, Term: { } saved })
        {
            logger.LogInformation("Saved taxonomy term {Facet}/{TermKey} at version {Version}.", saved.Facet, saved.Key, saved.Version);
        }

        return await RespondAsync(result, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminTaxonomyTermServiceModel>> SetStateAsync(
        Guid id, TaxonomyTermStateViewModel input, string state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Version is not { } version || version < 1)
        {
            return Invalid([("version", "Load the term again, then make your change.")]);
        }

        var current = await data.FindAsync(id, cancellationToken).ConfigureAwait(false);
        var recorded = new AdminAuditEntryDraft(
            state == TaxonomyTermStates.Retired ? AdminAuditActions.TaxonomyTermRetired : AdminAuditActions.TaxonomyTermReinstated,
            AdminAuditSubject.Of(id, Named(current)),
            From: current?.State,
            To: state);

        var result = await data.SetStateAsync(id, version, state, clock.UtcNow, recorded, cancellationToken).ConfigureAwait(false);
        if (result is { Status: TaxonomyWriteStatus.Saved, Term: { } saved })
        {
            logger.LogInformation("Taxonomy term {Facet}/{TermKey} is {State} at version {Version}.", saved.Facet, saved.Key, saved.State, saved.Version);
        }

        return await RespondAsync(result, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminTaxonomyTermServiceModel>> MergeAsync(
        Guid id, MergeTaxonomyTermViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<(string Field, string Message)>();
        if (input.Version is not { } version || version < 1)
        {
            errors.Add(("version", "Load the term again, then make your change."));
            version = 0;
        }

        if (input.IntoTermId is not { } targetId)
        {
            errors.Add(("intoTermId", "Choose the term to merge it into."));
            targetId = Guid.Empty;
        }

        if (input.IntoVersion is not { } targetVersion || targetVersion < 1)
        {
            errors.Add(("intoVersion", "Load the other term again, then merge."));
            targetVersion = 0;
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        if (targetId == id)
        {
            return MergeInvalid("Choose a different term: one cannot be merged into itself.");
        }

        if (await data.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return NotFound();
        }

        if (source.State == TaxonomyTermStates.Merged)
        {
            return MergedError();
        }

        if (await data.FindAsync(targetId, cancellationToken).ConfigureAwait(false) is not { } target)
        {
            return MergeInvalid("There is no term to merge it into. Choose another.");
        }

        // Across facets is refused rather than allowed and tidied up: "grill" the equipment and "grilling" the
        // technique are two labels, and a recipe's terms are stored and read facet by facet, so a merge between them
        // would move a term to a facet no recipe asked for it in.
        if (target.Facet != source.Facet)
        {
            return MergeInvalid(
                $"\"{Name(target)}\" is a {target.Facet} term and this one is a {source.Facet} term. Merge within one facet.");
        }

        if (target.State != TaxonomyTermStates.Active)
        {
            return MergeInvalid($"\"{Name(target)}\" is {target.State}. Merge into an active term.");
        }

        if (source.Version != version || target.Version != targetVersion)
        {
            return OperationError.Of(CatalogErrorCodes.TaxonomyTermStale, StaleMessage);
        }

        // Recorded on the term that goes, naming the one it goes into: the row has to say where its recipes went.
        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.TaxonomyTermMerged,
            AdminAuditSubject.Of(id, Named(source)),
            From: source.State,
            To: $"{TaxonomyTermStates.Merged}:{target.Key}");

        var result = await data.MergeAsync(id, version, targetId, targetVersion, clock.UtcNow, recorded, cancellationToken)
            .ConfigureAwait(false);

        if (result.Status == TaxonomyWriteStatus.Saved)
        {
            logger.LogInformation(
                "Merged taxonomy term {Facet}/{TermKey} into {TargetKey}.", source.Facet, source.Key, target.Key);
        }

        return await RespondAsync(result, cancellationToken).ConfigureAwait(false);
    }

    public TaxonomyReferenceServiceModel Reference() => new(
        TaxonomyFacets.All,
        TaxonomyTermStates.All,
        options.Value.SupportedLocales,
        CatalogVocabulary.DefaultLocale,
        new TaxonomyLimitsServiceModel(
            TaxonomyLimits.KeyMaxLength,
            TaxonomyLimits.NameMaxLength,
            TaxonomyLimits.LedeMaxLength,
            TaxonomyLimits.ParagraphMaxLength,
            TaxonomyLimits.MaxParagraphs));

    /// <summary>
    /// What is wrong with the words a write sends, or the draft to store. A term has words in at least the default
    /// locale, one locale at most once, and a lede and paragraphs within the lengths the reference read publishes.
    /// </summary>
    private TaxonomyTermDraftWords? CheckWords(
        IReadOnlyList<TaxonomyTermWordsViewModel?>? input, List<(string Field, string Message)> errors)
    {
        if (input is null || input.Count == 0)
        {
            errors.Add(("words", "Give the term its words in at least " + CatalogVocabulary.DefaultLocale + "."));
            return null;
        }

        var words = new List<TaxonomyNameRecord>();
        for (var index = 0; index < input.Count; index++)
        {
            var path = $"words[{index}]";
            var entry = input[index];
            if (entry is null)
            {
                errors.Add((path, "Give a locale and a name."));
                continue;
            }

            var locale = entry.Locale?.Trim() ?? string.Empty;
            var served = options.Value.SupportedLocales.FirstOrDefault(
                supported => string.Equals(supported, locale, StringComparison.OrdinalIgnoreCase));
            if (served is null)
            {
                errors.Add(($"{path}.locale", $"Use one of the catalogue's languages: {string.Join(", ", options.Value.SupportedLocales)}."));
                continue;
            }

            if (words.Any(already => string.Equals(already.Locale, served, StringComparison.Ordinal)))
            {
                errors.Add(($"{path}.locale", $"{served} is given twice."));
                continue;
            }

            var name = entry.Name?.Trim() ?? string.Empty;
            if (name.Length == 0 || name.Length > TaxonomyLimits.NameMaxLength)
            {
                errors.Add(($"{path}.name", $"Give a name of up to {TaxonomyLimits.NameMaxLength} characters."));
                continue;
            }

            var lede = string.IsNullOrWhiteSpace(entry.Lede) ? null : entry.Lede.Trim();
            if (lede?.Length > TaxonomyLimits.LedeMaxLength)
            {
                errors.Add(($"{path}.lede", $"Keep the sentence to {TaxonomyLimits.LedeMaxLength} characters."));
                continue;
            }

            // A blank box is no paragraph: a form with three empty ones is no copy, not three empty paragraphs.
            var paragraphs = (entry.Paragraphs ?? [])
                .Where(paragraph => !string.IsNullOrWhiteSpace(paragraph))
                .Select(paragraph => paragraph!.Trim())
                .ToList();

            if (paragraphs.Count > TaxonomyLimits.MaxParagraphs)
            {
                errors.Add(($"{path}.paragraphs", $"Keep it to {TaxonomyLimits.MaxParagraphs} paragraphs."));
                continue;
            }

            if (paragraphs.Any(paragraph => paragraph.Length > TaxonomyLimits.ParagraphMaxLength))
            {
                errors.Add(($"{path}.paragraphs", $"Keep each paragraph to {TaxonomyLimits.ParagraphMaxLength} characters."));
                continue;
            }

            words.Add(new TaxonomyNameRecord(served, name, lede, paragraphs));
        }

        if (errors.Count > 0)
        {
            return null;
        }

        // The default locale's words are what every page falls back to, so a term without them would be drawn as its
        // bare key (PC-130's rule, which Recipes' projection refuses a term for).
        if (!words.Any(entry => string.Equals(entry.Locale, CatalogVocabulary.DefaultLocale, StringComparison.Ordinal)))
        {
            errors.Add(("words", $"Give the term its words in {CatalogVocabulary.DefaultLocale}."));
            return null;
        }

        return new TaxonomyTermDraftWords(words);
    }

    private async Task<OperationResult<AdminTaxonomyTermServiceModel>> RespondAsync(
        TaxonomyWriteResult result, CancellationToken cancellationToken) => result.Status switch
        {
            TaxonomyWriteStatus.Saved when result.Term is { } term => await ToAdminAsync(term, cancellationToken).ConfigureAwait(false),
            TaxonomyWriteStatus.NotFound => NotFound(),
            TaxonomyWriteStatus.Merged => MergedError(),
            TaxonomyWriteStatus.KeyTaken => OperationError.Of(
                CatalogErrorCodes.TaxonomyTermKeyTaken, "That facet already has a term with this key. Choose another, or merge into the one that has it."),
            TaxonomyWriteStatus.Stale => OperationError.Of(CatalogErrorCodes.TaxonomyTermStale, StaleMessage),
            _ => OperationError.Of(CatalogErrorCodes.TaxonomyTermInvalid, InvalidMessage),
        };

    private async Task<AdminTaxonomyTermServiceModel> ToAdminAsync(TaxonomyTermRecord term, CancellationToken cancellationToken)
    {
        var survivor = term.MergedIntoId is { } into
            ? await data.FindSurvivorAsync(into, CatalogVocabulary.DefaultLocale, CatalogVocabulary.DefaultLocale, cancellationToken)
                .ConfigureAwait(false)
            : null;

        return new AdminTaxonomyTermServiceModel(
            term.Id,
            term.Facet,
            term.Key,
            term.State,
            term.Version,
            survivor,
            [
                .. term.Words().Select(words => new TaxonomyTermWordsServiceModel(
                    words.Locale, words.Name, words.Lede, words.Paragraphs)),
            ],
            term.CreatedAt,
            term.UpdatedAt);
    }

    /// <summary>The term as the audit row names it: <c>cuisine/italian</c>, or nothing when there is no such term.</summary>
    private static string? Named(TaxonomyTermRecord? term) => term is null ? null : $"{term.Facet}/{term.Key}";

    private static string Name(TaxonomyTermRecord term) =>
        term.Names.FirstOrDefault(name => name.Locale == CatalogVocabulary.DefaultLocale)?.Name ?? term.Key;

    private static OperationError NotFound() =>
        OperationError.Of(CatalogErrorCodes.TaxonomyTermNotFound, "There is no such taxonomy term.");

    private static OperationError MergedError() => OperationError.Of(
        CatalogErrorCodes.TaxonomyTermMerged, "This term has been merged into another, which answers for it. Change that one instead.");

    private static OperationError MergeInvalid(string message) =>
        new(CatalogErrorCodes.TaxonomyMergeInvalid, message, new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["intoTermId"] = [message],
        });

    private static OperationError Invalid(IReadOnlyList<(string Field, string Message)> errors) =>
        new(CatalogErrorCodes.TaxonomyTermInvalid, InvalidMessage, errors
            .GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));

    private static string? Error(List<(string Field, string Message)> errors, string field, string message)
    {
        errors.Add((field, message));
        return null;
    }

    /// <summary>A cursor is the facet and the key the page ended at, which is the order the list is read in.</summary>
    private static string EncodeCursor(string facet, string key) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{facet}\u001f{key}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static (string Facet, string Key)? DecodeCursor(string cursor)
    {
        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(base64)).Split('\u001f');
            return parts.Length == 2 && TaxonomyFacets.All.Contains(parts[0], StringComparer.Ordinal) && IngredientRules.IsValidKey(parts[1])
                ? (parts[0], parts[1])
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

internal static class TaxonomyTermRecordExtensions
{
    /// <summary>The term's words, the default locale first, which is how the editors' form reads them.</summary>
    public static IEnumerable<TaxonomyNameRecord> Words(this TaxonomyTermRecord term) => term.Names
        .OrderByDescending(name => name.Locale == CatalogVocabulary.DefaultLocale)
        .ThenBy(name => name.Locale, StringComparer.Ordinal);
}
