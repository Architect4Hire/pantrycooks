using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain.Data;
using PantryCooks.Commerce.Domain.Managers.Affiliates;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain.Business;

/// <summary>
/// The editors' changes to the affiliate links (GR-09, RP.4.6): add one, change one, turn one off and on. Every change
/// names the version it was read at and is written to the admin audit log in the save that makes it.
/// </summary>
internal interface IAffiliateLinkBusiness
{
    Task<OperationResult<AffiliateDeskPageServiceModel>> ListAsync(
        bool editable, string? state, string? kind, string? query, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateLinkDeskServiceModel>> GetAsync(bool editable, Guid id, CancellationToken cancellationToken);

    /// <summary>What a link may be for: Catalog's offered equipment or ingredients whose name holds the words.</summary>
    Task<OperationResult<AffiliateSubjectsServiceModel>> SubjectsAsync(
        string? kind, string? query, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateLinkDeskServiceModel>> CreateAsync(
        CreateAffiliateLinkViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateLinkDeskServiceModel>> SaveAsync(
        Guid id, SaveAffiliateLinkViewModel input, CancellationToken cancellationToken);

    /// <summary>Turns a link off or on. One already so is answered as it is, and nothing is recorded.</summary>
    Task<OperationResult<AffiliateLinkDeskServiceModel>> SetStateAsync(
        Guid id, AffiliateLinkStateViewModel input, string state, CancellationToken cancellationToken);
}

internal sealed class AffiliateLinkBusiness(
    IAffiliateLinkDataLayer links, ICatalogSubjectDataLayer subjects, IClock clock) : IAffiliateLinkBusiness
{
    private const string EveryState = "all";

    public async Task<OperationResult<AffiliateDeskPageServiceModel>> ListAsync(
        bool editable, string? state, string? kind, string? query, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();

        var stateFilter = Blank(state) ?? EveryState;
        if (stateFilter != EveryState && !AffiliateLinkStates.All.Contains(stateFilter, StringComparer.Ordinal))
        {
            errors.Add(("state", "Choose active, off or all."));
        }

        var kindFilter = Blank(kind);
        if (kindFilter is not null && !AffiliateSubjectKinds.IsKnown(kindFilter))
        {
            errors.Add(("kind", "Choose equipment or ingredient."));
        }

        var words = Blank(query);
        if (words?.Length > AffiliateLimits.Product)
        {
            errors.Add(("q", $"Keep it to {AffiliateLimits.Product} characters."));
        }

        var after = string.IsNullOrWhiteSpace(cursor) ? null : AffiliateCursor.Read(cursor);
        if (!string.IsNullOrWhiteSpace(cursor) && after is null)
        {
            errors.Add(("cursor", "Start the list again."));
        }

        if (limit is < 1 or > AffiliateLimits.MaxPageSize)
        {
            errors.Add(("limit", $"Ask for between 1 and {AffiliateLimits.MaxPageSize}."));
        }

        if (errors.Count > 0)
        {
            return Invalid(AffiliateErrorCodes.DeskInvalid, "The list cannot be read that way.", errors);
        }

        var (rows, more) = await links.PageAsync(
            new AffiliateListFilter(stateFilter == EveryState ? null : stateFilter, kindFilter, words, after),
            limit ?? AffiliateLimits.DefaultPageSize,
            cancellationToken).ConfigureAwait(false);

        return new AffiliateDeskPageServiceModel(
            await DescribeAsync(rows, editable, cancellationToken).ConfigureAwait(false),
            more ? AffiliateCursor.Write(rows[^1].Link.UpdatedAt, rows[^1].Link.Id) : null,
            editable);
    }

    public async Task<OperationResult<AffiliateLinkDeskServiceModel>> GetAsync(
        bool editable, Guid id, CancellationToken cancellationToken) =>
        await links.ReadAsync(id, cancellationToken).ConfigureAwait(false) is { } row
            ? (await DescribeAsync([row], editable, cancellationToken).ConfigureAwait(false))[0]
            : NotFound();

    public async Task<OperationResult<AffiliateSubjectsServiceModel>> SubjectsAsync(
        string? kind, string? query, CancellationToken cancellationToken)
    {
        if (!AffiliateSubjectKinds.IsKnown(kind))
        {
            return OperationError.ForField(
                AffiliateErrorCodes.DeskInvalid, "A link is for equipment or an ingredient.", "kind", "Choose equipment or ingredient.");
        }

        var words = Blank(query);
        if (words?.Length > CatalogSubjectLengths.Name)
        {
            return OperationError.ForField(
                AffiliateErrorCodes.DeskInvalid, "Nothing has a name that long.", "q", $"Keep it to {CatalogSubjectLengths.Name} characters.");
        }

        var found = await subjects
            .NamedAsync(kind!, Offered, words, AffiliateLimits.MaxSubjects, cancellationToken)
            .ConfigureAwait(false);

        return new AffiliateSubjectsServiceModel(
            [.. found.Select(subject => new AffiliateSubjectServiceModel(subject.Id, subject.Kind, subject.Key, subject.Name))]);
    }

    public async Task<OperationResult<AffiliateLinkDeskServiceModel>> CreateAsync(
        CreateAffiliateLinkViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<(string Field, string Message)>();
        var words = ReadWords(input.Product, input.Retailer, input.Url, errors);
        var subject = await SubjectAsync(input.SubjectKind, input.SubjectId, current: null, errors, cancellationToken).ConfigureAwait(false);
        if (errors.Count > 0)
        {
            return Refused(errors);
        }

        var now = clock.UtcNow;
        var link = new AffiliateLink
        {
            Id = Guid.CreateVersion7(now),
            SubjectKind = subject!.Kind,
            SubjectId = subject.Id,
            Product = words.Product,
            Retailer = words.Retailer,
            Url = words.Url,
            State = AffiliateLinkStates.Active,
            CreatedAt = now,
            UpdatedAt = now,
            Version = 1,
        };

        await links.AddAsync(
            link,
            new AdminAuditEntryDraft(
                AdminAuditActions.AffiliateLinkCreated, AdminAuditSubject.Of(link.Id, link.Product), To: AffiliateLinkStates.Active),
            cancellationToken).ConfigureAwait(false);

        return await GetAsync(editable: true, link.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AffiliateLinkDeskServiceModel>> SaveAsync(
        Guid id, SaveAffiliateLinkViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (await links.ReadAsync(id, cancellationToken).ConfigureAwait(false) is not { } current)
        {
            return NotFound();
        }

        var errors = new List<(string Field, string Message)>();
        var version = Version(input.Version, errors);
        var words = ReadWords(input.Product, input.Retailer, input.Url, errors);
        var subject = await SubjectAsync(input.SubjectKind, input.SubjectId, current, errors, cancellationToken).ConfigureAwait(false);
        if (errors.Count > 0)
        {
            return Refused(errors);
        }

        var outcome = await links.ChangeAsync(
            id,
            version,
            link => (link.SubjectKind, link.SubjectId, link.Product, link.Retailer, link.Url) =
                (subject!.Kind, subject.Id, words.Product, words.Retailer, words.Url),
            clock.UtcNow,
            new AdminAuditEntryDraft(
                AdminAuditActions.AffiliateLinkSaved,
                AdminAuditSubject.Of(id, words.Product),
                From: current.Link.State,
                To: current.Link.State),
            cancellationToken).ConfigureAwait(false);

        return await AfterAsync(id, outcome, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AffiliateLinkDeskServiceModel>> SetStateAsync(
        Guid id, AffiliateLinkStateViewModel input, string state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<(string Field, string Message)>();
        var version = Version(input.Version, errors);
        if (errors.Count > 0)
        {
            return Refused(errors);
        }

        if (await links.ReadAsync(id, cancellationToken).ConfigureAwait(false) is not { } current)
        {
            return NotFound();
        }

        if (current.Link.State == state)
        {
            return await GetAsync(editable: true, id, cancellationToken).ConfigureAwait(false);
        }

        var outcome = await links.ChangeAsync(
            id,
            version,
            link => link.State = state,
            clock.UtcNow,
            new AdminAuditEntryDraft(
                state == AffiliateLinkStates.Off ? AdminAuditActions.AffiliateLinkTurnedOff : AdminAuditActions.AffiliateLinkTurnedOn,
                AdminAuditSubject.Of(id, current.Link.Product),
                From: current.Link.State,
                To: state),
            cancellationToken).ConfigureAwait(false);

        return await AfterAsync(id, outcome, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The state both a term and an ingredient are in while Catalog offers them.</summary>
    private const string Offered = TaxonomyTermStates.Active;

    /// <summary>The words of a link as they are kept; every field that cannot be is named in <paramref name="errors"/>.</summary>
    private static (string Product, string Retailer, string Url) ReadWords(
        string? product, string? retailer, string? url, List<(string Field, string Message)> errors)
    {
        string Bounded(string? given, string field, int most)
        {
            var read = Blank(given);
            if (read is null || read.Length > most)
            {
                errors.Add((field, $"Write up to {most} characters."));
            }

            return read ?? string.Empty;
        }

        var address = AffiliateUrls.Read(url);
        if (address is null)
        {
            errors.Add(("url", $"Paste the full https address the affiliate programme gave you, up to {AffiliateLimits.Url} characters."));
        }

        return (
            Bounded(product, "product", AffiliateLimits.Product),
            Bounded(retailer, "retailer", AffiliateLimits.Retailer),
            address ?? string.Empty);
    }

    /// <summary>
    /// What the link is for, or null with the reason in <paramref name="errors"/>. It must be offered — except that a
    /// link already for something Catalog has since retired may keep it, so its address can still be put right.
    /// </summary>
    private async Task<CatalogSubject?> SubjectAsync(
        string? kind, Guid? id, AffiliateRow? current, List<(string Field, string Message)> errors, CancellationToken cancellationToken)
    {
        if (!AffiliateSubjectKinds.IsKnown(kind))
        {
            errors.Add(("subjectKind", "Choose equipment or ingredient."));
            return null;
        }

        if (id is { } wanted)
        {
            if (current?.Subject is { } held && held.Id == wanted && held.Kind == kind)
            {
                return held;
            }

            if ((await subjects.FindAsync([wanted], cancellationToken).ConfigureAwait(false)).SingleOrDefault() is { } found
                && found.Kind == kind
                && found.State == Offered)
            {
                return found;
            }
        }

        errors.Add(("subjectId", "Choose one the catalogue offers."));
        return null;
    }

    private async Task<OperationResult<AffiliateLinkDeskServiceModel>> AfterAsync(
        Guid id, AffiliateWriteOutcome outcome, CancellationToken cancellationToken) => outcome switch
        {
            AffiliateWriteOutcome.Written => await GetAsync(editable: true, id, cancellationToken).ConfigureAwait(false),
            AffiliateWriteOutcome.NotFound => NotFound(),
            _ => OperationError.ForField(
                AffiliateErrorCodes.Stale,
                "Somebody else changed this link while you had it open. Nothing was written.",
                "version",
                "Read it again, then make your change."),
        };

    private async Task<IReadOnlyList<AffiliateLinkDeskServiceModel>> DescribeAsync(
        IReadOnlyList<AffiliateRow> rows, bool editable, CancellationToken cancellationToken)
    {
        var shown = await links.NewestForAsync([.. rows.Select(row => row.SubjectId).Distinct()], cancellationToken).ConfigureAwait(false);

        return [.. rows.Select(row =>
        {
            var offered = row.Subject?.State == Offered;
            return new AffiliateLinkDeskServiceModel(
                row.Link.Id,
                row.Link.Product,
                row.Link.Retailer,
                row.Link.Url,
                row.Link.SubjectKind,
                row.SubjectId,
                row.Subject?.Name ?? string.Empty,
                offered,
                row.Link.State,
                offered && shown.GetValueOrDefault(row.SubjectId)?.Id == row.Link.Id,
                row.Link.CreatedAt,
                row.Link.UpdatedAt,
                row.Link.Version,
                editable);
        })];
    }

    private static int Version(int? given, List<(string Field, string Message)> errors)
    {
        if (given is { } version and >= 1)
        {
            return version;
        }

        errors.Add(("version", "Load the link again, then make your change."));
        return 0;
    }

    private static string? Blank(string? given) => string.IsNullOrWhiteSpace(given) ? null : given.Trim();

    private static OperationError NotFound() => OperationError.Of(AffiliateErrorCodes.NotFound, "There is no such link.");

    private static OperationError Refused(List<(string Field, string Message)> errors) =>
        Invalid(AffiliateErrorCodes.Invalid, "Check the highlighted fields.", errors);

    private static OperationError Invalid(string code, string message, List<(string Field, string Message)> errors) => new(
        code,
        message,
        errors.GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
}
