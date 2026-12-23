using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.Commerce.Domain.Managers.Affiliates;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain.Data;

/// <summary>What a write to a link did.</summary>
internal enum AffiliateWriteOutcome
{
    Written,
    NotFound,

    /// <summary>The link changed under the caller. Nothing was written.</summary>
    Stale,
}

/// <summary>A link and what it is for now: the subject it names, or the one that stands for it since a merge.</summary>
internal sealed record AffiliateRow(AffiliateLink Link, CatalogSubject? Subject)
{
    /// <summary>What it is for: the survivor's id, or the link's own where the projection has neither.</summary>
    public Guid SubjectId => Subject?.Id ?? Link.SubjectId;
}

/// <summary>
/// The links' complete persistence operations. A write is one save, carrying the change and its row in the append-only
/// admin audit log (RP.3.1), so a refused change records nothing.
/// </summary>
internal interface IAffiliateLinkDataLayer
{
    Task<AffiliateRow?> ReadAsync(Guid id, CancellationToken cancellationToken);

    Task<(IReadOnlyList<AffiliateRow> Rows, bool More)> PageAsync(
        AffiliateListFilter filter, int take, CancellationToken cancellationToken);

    /// <summary>The active links among these, in no order.</summary>
    Task<IReadOnlyList<AffiliateRow>> ActiveAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// The link recipe pages show for each of these subjects: the newest active one that is for it, or for anything
    /// merged into it. A subject with none is not in the answer.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, AffiliateLink>> NewestForAsync(
        IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken);

    Task AddAsync(AffiliateLink link, AdminAuditEntryDraft recorded, CancellationToken cancellationToken);

    /// <summary>Applies <paramref name="change"/> to the link as it stands at <paramref name="version"/>.</summary>
    Task<AffiliateWriteOutcome> ChangeAsync(
        Guid id, int version, Action<AffiliateLink> change, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken);
}

internal sealed class AffiliateLinkDataLayer(
    CommerceDbContext context, IAffiliateLinkRepository links, ICatalogSubjectRepository subjects, IAdminAuditLog audit)
    : IAffiliateLinkDataLayer
{
    public async Task<AffiliateRow?> ReadAsync(Guid id, CancellationToken cancellationToken) =>
        await links.ReadAsync(id, cancellationToken).ConfigureAwait(false) is { } link
            ? (await WithSubjectsAsync([link], cancellationToken).ConfigureAwait(false))[0]
            : null;

    public async Task<(IReadOnlyList<AffiliateRow> Rows, bool More)> PageAsync(
        AffiliateListFilter filter, int take, CancellationToken cancellationToken)
    {
        var page = await links.PageAsync(filter, take + 1, cancellationToken).ConfigureAwait(false);
        return (await WithSubjectsAsync([.. page.Take(take)], cancellationToken).ConfigureAwait(false), page.Count > take);
    }

    public async Task<IReadOnlyList<AffiliateRow>> ActiveAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await WithSubjectsAsync(await links.ActiveAsync(ids, cancellationToken).ConfigureAwait(false), cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, AffiliateLink>> NewestForAsync(
        IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken)
    {
        if (subjectIds.Count == 0)
        {
            return new Dictionary<Guid, AffiliateLink>();
        }

        // Each subject answers for itself and for everything merged into it.
        var answersAs = subjectIds.Distinct().ToDictionary(id => id);
        foreach (var merged in await subjects.MergedIntoAsync(subjectIds, cancellationToken).ConfigureAwait(false))
        {
            answersAs[merged.Id] = merged.MergedIntoId!.Value;
        }

        return (await links.ActiveForAsync(answersAs.Keys, cancellationToken).ConfigureAwait(false))
            .GroupBy(link => answersAs[link.SubjectId])
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(link => link.CreatedAt).ThenByDescending(link => link.Id).First());
    }

    public async Task AddAsync(AffiliateLink link, AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        links.Add(link);
        audit.Record(recorded);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<AffiliateWriteOutcome> ChangeAsync(
        Guid id, int version, Action<AffiliateLink> change, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        if (await links.TrackAsync(id, cancellationToken).ConfigureAwait(false) is not { } link)
        {
            return AffiliateWriteOutcome.NotFound;
        }

        if (link.Version != version)
        {
            return AffiliateWriteOutcome.Stale;
        }

        change(link);
        link.UpdatedAt = now;
        link.Version++;
        audit.Record(recorded);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return AffiliateWriteOutcome.Written;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two editors wrote from one reading: the version let exactly one of them, and the other's audit row went
            // back with its change.
            context.ChangeTracker.Clear();
            return AffiliateWriteOutcome.Stale;
        }
    }

    private async Task<IReadOnlyList<AffiliateRow>> WithSubjectsAsync(
        IReadOnlyCollection<AffiliateLink> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var named = (await subjects.FindAsync([.. rows.Select(link => link.SubjectId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(subject => subject.Id);
        var into = named.Values.Select(subject => subject.MergedIntoId).OfType<Guid>().Distinct().ToList();
        List<CatalogSubject> found = into.Count == 0 ? [] : await subjects.FindAsync(into, cancellationToken).ConfigureAwait(false);
        var survivors = found.ToDictionary(subject => subject.Id);

        return [.. rows.Select(link =>
        {
            var subject = named.GetValueOrDefault(link.SubjectId);

            // A survivor that has not arrived yet leaves the link reading as what it was saved for.
            return new AffiliateRow(
                link,
                subject?.MergedIntoId is { } survivor && survivors.TryGetValue(survivor, out var now) ? now : subject);
        })];
    }
}
