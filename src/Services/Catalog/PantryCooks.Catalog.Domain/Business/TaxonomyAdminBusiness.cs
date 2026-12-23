using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Text;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain.Business;

/// <summary>
/// The editors' changes to the taxonomy (AD-04, RP.4.5): create, rename, write a hub's copy, retire, reinstate and
/// merge. Every change names the version it was read at, so one editor never silently overwrites another's.
/// </summary>
/// <remarks>
/// <para>
/// There is no delete. A term in use is never deleted (AD-04), and Catalog cannot know whether one is in use without
/// asking every service that might hold it — so none is, and a mistake is retired or merged.
/// </para>
/// <para>
/// A term's key is never changed either (PC-128): it is a hub's public address. A wrong one is put right by creating
/// the right term and merging the wrong one into it, which moves every recipe and redirects the address.
/// </para>
/// </remarks>
internal interface ITaxonomyAdminBusiness
{
    Task<OperationResult<AdminTaxonomyTermPageServiceModel>> ListAsync(
        string? facet, string? state, string? query, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> CreateAsync(CreateTaxonomyTermViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> SaveAsync(Guid id, SaveTaxonomyTermViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> SetStateAsync(
        Guid id, TaxonomyTermStateViewModel input, string state, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> MergeAsync(Guid id, MergeTaxonomyTermViewModel input, CancellationToken cancellationToken);
}

internal sealed class TaxonomyAdminBusiness(
    ITaxonomyAdminDataLayer data,
    IOptions<CatalogOptions> options,
    IClock clock,
    ILogger<TaxonomyAdminBusiness> logger) : ITaxonomyAdminBusiness
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 100;

    private const string Locale = CatalogVocabulary.DefaultLocale;
    private const string LoadAgain = "Load the term again, then make your change.";

    private static readonly string[] States = [TaxonomyTermStates.Active, TaxonomyTermStates.Retired, TaxonomyTermStates.Merged];

    public async Task<OperationResult<AdminTaxonomyTermPageServiceModel>> ListAsync(
        string? facet, string? state, string? query, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();

        var facetFilter = Blank(facet);
        if (facetFilter is not null && !TaxonomyRules.IsFacet(facetFilter))
        {
            errors.Add(("facet", $"Choose one of: {string.Join(", ", TaxonomyFacets.All)}."));
        }

        var stateFilter = Blank(state) ?? TaxonomyTermStates.Active;
        if (stateFilter != "all" && !States.Contains(stateFilter, StringComparer.Ordinal))
        {
            errors.Add(("state", "Choose active, retired, merged or all."));
        }

        var words = Blank(query);
        if (words?.Length > TaxonomyLimits.NameMaxLength)
        {
            errors.Add(("q", $"Keep it to {TaxonomyLimits.NameMaxLength} characters."));
        }

        var after = string.IsNullOrEmpty(cursor) ? null : DecodeCursor(cursor);
        if (!string.IsNullOrEmpty(cursor) && after is null)
        {
            errors.Add(("cursor", "Start the list again."));
        }

        if (limit is < 1 or > MaxPageSize)
        {
            errors.Add(("limit", $"Ask for between 1 and {MaxPageSize}."));
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var pageSize = limit ?? DefaultPageSize;
        var rows = await data.ListAsync(
            new TaxonomyListFilter(facetFilter, stateFilter == "all" ? null : stateFilter, words, after), pageSize + 1, cancellationToken)
            .ConfigureAwait(false);

        var page = rows.Take(pageSize).ToList();
        var survivors = (await data.FindManyAsync(
                [.. page.Select(term => term.MergedIntoId).OfType<Guid>().Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(term => term.Id);

        return new AdminTaxonomyTermPageServiceModel(
            [
                .. page.Select(term => new AdminTaxonomyTermSummaryServiceModel(
                    term.Id,
                    term.Facet,
                    term.Key,
                    term.NameIn(Locale),
                    term.State,
                    term.Version,
                    TaxonomyRules.HasHub(term.Facet),
                    term.Landing.Count > 0,
                    term.MergedIntoId is { } into && survivors.TryGetValue(into, out var survivor) ? StandsFor(survivor) : null,
                    term.UpdatedAt)),
            ],
            rows.Count > pageSize ? EncodeCursor(page[^1]) : null);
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
        var known = TaxonomyRules.IsFacet(facet);
        if (!known)
        {
            errors.Add(("facet", $"Choose one of: {string.Join(", ", TaxonomyFacets.All)}."));
        }

        var key = input.Key?.Trim() ?? string.Empty;
        if (!TaxonomyRules.IsKey(key))
        {
            errors.Add(("key", $"Use 2 to {TaxonomyLimits.KeyMaxLength} lower-case letters, digits and single hyphens, such as \"middle-eastern\"."));
        }

        var names = TaxonomyRules.Names(input.Names, options.Value.SupportedLocales, errors);
        var landing = known ? TaxonomyRules.Landing(facet, input.Landing, options.Value.SupportedLocales, errors) : null;
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        if (await NameTakenAsync(facet, names, except: null, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            return taken;
        }

        var now = clock.UtcNow;
        var draft = new TaxonomyTermDraft(Guid.CreateVersion7(now), facet, key, names, landing);
        var result = await data.CreateAsync(
            draft,
            now,
            new AdminAuditEntryDraft(AdminAuditActions.TaxonomyTermCreated, Subject(draft.Id, facet, key), To: TaxonomyTermStates.Active),
            cancellationToken).ConfigureAwait(false);

        return await RespondAsync(result, "Created", cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminTaxonomyTermServiceModel>> SaveAsync(
        Guid id, SaveTaxonomyTermViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (await data.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { } current)
        {
            return NotFound();
        }

        var errors = new List<(string Field, string Message)>();
        var version = Version(input.Version, "version", errors);
        var names = TaxonomyRules.Names(input.Names, options.Value.SupportedLocales, errors);
        var landing = TaxonomyRules.Landing(current.Facet, input.Landing, options.Value.SupportedLocales, errors);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        // Only an offered term has to be told apart from the others: a retired one is checked when it comes back.
        if (current.State == TaxonomyTermStates.Active
            && await NameTakenAsync(current.Facet, names, id, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            return taken;
        }

        var result = await data.SaveAsync(
            id,
            version,
            names,
            landing,
            clock.UtcNow,
            new AdminAuditEntryDraft(AdminAuditActions.TaxonomyTermSaved, Subject(id, current.Facet, current.Key)),
            cancellationToken).ConfigureAwait(false);

        return await RespondAsync(result, "Saved", cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminTaxonomyTermServiceModel>> SetStateAsync(
        Guid id, TaxonomyTermStateViewModel input, string state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<(string Field, string Message)>();
        var version = Version(input.Version, "version", errors);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        if (await data.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { } current)
        {
            return NotFound();
        }

        // Another term may have taken its name while it was away.
        if (current.State == TaxonomyTermStates.Retired && state == TaxonomyTermStates.Active
            && await NameTakenAsync(current.Facet, current.Names, id, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            return taken;
        }

        // Retire and reinstate are two actions, not one with a value: the log reads as a list of what was done.
        var retiring = state == TaxonomyTermStates.Retired;
        var result = await data.SetStateAsync(
            id,
            version,
            state,
            clock.UtcNow,
            new AdminAuditEntryDraft(
                retiring ? AdminAuditActions.TaxonomyTermRetired : AdminAuditActions.TaxonomyTermReinstated,
                Subject(id, current.Facet, current.Key),
                From: current.State,
                To: state),
            cancellationToken).ConfigureAwait(false);

        return await RespondAsync(result, retiring ? "Retired" : "Reinstated", cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminTaxonomyTermServiceModel>> MergeAsync(
        Guid id, MergeTaxonomyTermViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<(string Field, string Message)>();
        var version = Version(input.Version, "version", errors);
        var targetVersion = Version(input.IntoVersion, "intoVersion", errors);
        if (input.IntoTermId is not { } targetId || targetId == Guid.Empty)
        {
            errors.Add(("intoTermId", "Choose the term to merge it into."));
            targetId = Guid.Empty;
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
            return MergedAlready();
        }

        if (await data.FindAsync(targetId, cancellationToken).ConfigureAwait(false) is not { } target)
        {
            return MergeInvalid("There is no term to merge it into. Choose another.");
        }

        // A cuisine and an occasion are answers to different questions: a recipe moved from one to the other would be
        // described by something nobody said about it.
        if (target.Facet != source.Facet)
        {
            return MergeInvalid("Merge a term only into another of the same kind.");
        }

        if (target.State != TaxonomyTermStates.Active)
        {
            return MergeInvalid($"\"{target.NameIn(Locale)}\" is {target.State}. Merge into a term that is offered.");
        }

        // Recorded on the term that goes, naming the one it goes into: the row has to say where its recipes went.
        var result = await data.MergeAsync(
            id,
            version,
            targetId,
            targetVersion,
            clock.UtcNow,
            new AdminAuditEntryDraft(
                AdminAuditActions.TaxonomyTermMerged,
                Subject(id, source.Facet, source.Key),
                From: source.State,
                To: $"{TaxonomyTermStates.Merged}:{target.Key}"),
            cancellationToken).ConfigureAwait(false);

        return await RespondAsync(result, $"Merged {source.Key} into", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The refusal when another offered term of the facet reads the same, or null: "BBQ" and "bbq" are one word to
    /// the person choosing between them, whatever their keys say.
    /// </summary>
    private async Task<OperationError?> NameTakenAsync(
        string facet, IReadOnlyList<TaxonomyNameRecord> names, Guid? except, CancellationToken cancellationToken)
    {
        var offered = await data.ListActiveAsync(facet, cancellationToken).ConfigureAwait(false);

        for (var index = 0; index < names.Count; index++)
        {
            var wanted = MatchingForm.Normalize(names[index].Name);
            var owner = offered.FirstOrDefault(term => term.Id != except && term.Names.Any(name =>
                name.Locale == names[index].Locale && MatchingForm.Normalize(name.Name) == wanted));

            if (owner is not null)
            {
                return OperationError.ForField(
                    CatalogErrorCodes.TermNameTaken,
                    "Another term already has that name.",
                    $"names[{index}].name",
                    $"\"{names[index].Name}\" is already {owner.Key}. Use another name, or merge the two.");
            }
        }

        return null;
    }

    private async Task<OperationResult<AdminTaxonomyTermServiceModel>> RespondAsync(
        TaxonomyWriteResult result, string what, CancellationToken cancellationToken)
    {
        switch (result.Status)
        {
            case TaxonomyWriteStatus.Saved:
                logger.LogInformation(
                    "{What} taxonomy term {Facet}/{TermKey}, now at version {Version}.",
                    what, result.Term!.Facet, result.Term.Key, result.Term.Version);
                return await ToAdminAsync(result.Term, cancellationToken).ConfigureAwait(false);

            case TaxonomyWriteStatus.NotFound:
                return NotFound();

            case TaxonomyWriteStatus.Stale:
                return OperationError.Of(
                    CatalogErrorCodes.TermStale, "Someone else changed this term since you opened it. Load it again, then make your change.");

            case TaxonomyWriteStatus.Merged:
                return MergedAlready();

            case TaxonomyWriteStatus.KeyTaken:
                return OperationError.ForField(
                    CatalogErrorCodes.TermKeyTaken,
                    "That key has been used.",
                    "key",
                    "Choose another key. A retired or merged term keeps its own, because its page's address may still be linked to.");

            default:
                throw new InvalidOperationException($"Unknown write status {result.Status}.");
        }
    }

    private async Task<AdminTaxonomyTermServiceModel> ToAdminAsync(TaxonomyTermRecord term, CancellationToken cancellationToken)
    {
        var survivor = term.MergedIntoId is { } into
            ? await data.FindAsync(into, cancellationToken).ConfigureAwait(false)
            : null;

        return new AdminTaxonomyTermServiceModel(
            term.Id,
            term.Facet,
            term.Key,
            term.State,
            term.Version,
            TaxonomyRules.HasHub(term.Facet),
            survivor is null ? null : StandsFor(survivor),
            [.. term.Names.Select(name => new TaxonomyNameServiceModel(name.Locale, name.Name))],
            [.. term.Landing.Select(words => new TaxonomyLandingServiceModel(words.Locale, words.Lede, words.Body))],
            term.CreatedAt,
            term.UpdatedAt);
    }

    private static TaxonomyMergedIntoServiceModel StandsFor(TaxonomyTermRecord survivor) =>
        new(survivor.Id, survivor.Key, survivor.NameIn(Locale));

    /// <summary>A key is unique only within its facet, so a row that named the key alone would not say which term.</summary>
    private static AdminAuditSubject Subject(Guid id, string facet, string key) => AdminAuditSubject.Of(id, $"{facet}/{key}");

    private static int Version(int? given, string field, List<(string Field, string Message)> errors)
    {
        if (given is { } version && version >= 1)
        {
            return version;
        }

        errors.Add((field, LoadAgain));
        return 0;
    }

    private static string? Blank(string? given) => string.IsNullOrWhiteSpace(given) ? null : given.Trim();

    private static string EncodeCursor(TaxonomyTermRecord last) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{last.Facet}/{last.Key}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Where a page starts, or null for a cursor this list never wrote.</summary>
    private static (string Facet, string Key)? DecodeCursor(string cursor)
    {
        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(base64)).Split('/');

            return parts is [var facet, var key] && TaxonomyRules.IsFacet(facet) && TaxonomyRules.IsKey(key) ? (facet, key) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static OperationError NotFound() =>
        OperationError.Of(CatalogErrorCodes.TermNotFound, "There is no such term.");

    private static OperationError MergedAlready() =>
        OperationError.Of(CatalogErrorCodes.TermMerged, "This term has been merged into another. Change that one instead.");

    private static OperationError MergeInvalid(string message) =>
        OperationError.ForField(CatalogErrorCodes.TermMergeInvalid, message, "intoTermId", message);

    private static OperationError Invalid(List<(string Field, string Message)> errors) => new(
        CatalogErrorCodes.TermInvalid,
        "Check the highlighted fields.",
        errors.GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
}
