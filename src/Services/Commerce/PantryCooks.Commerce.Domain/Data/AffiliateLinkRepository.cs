using Microsoft.EntityFrameworkCore;
using PantryCooks.Commerce.Domain.Managers.Affiliates;

namespace PantryCooks.Commerce.Domain.Data;

/// <summary>What the desk's list is narrowed by; a null part narrows nothing.</summary>
internal sealed record AffiliateListFilter(string? State, string? Kind, string? Words, (DateTimeOffset At, Guid Id)? After);

/// <summary>The links' EF Core queries and writes, and nothing else.</summary>
internal interface IAffiliateLinkRepository
{
    /// <summary>One link, tracked, for a write.</summary>
    Task<AffiliateLink?> TrackAsync(Guid id, CancellationToken cancellationToken);

    Task<AffiliateLink?> ReadAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The desk's links, newest change first.</summary>
    Task<List<AffiliateLink>> PageAsync(AffiliateListFilter filter, int take, CancellationToken cancellationToken);

    /// <summary>The active links among these.</summary>
    Task<List<AffiliateLink>> ActiveAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The active links for these subjects.</summary>
    Task<List<AffiliateLink>> ActiveForAsync(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken);

    void Add(AffiliateLink link);
}

internal sealed class AffiliateLinkRepository(CommerceDbContext context) : IAffiliateLinkRepository
{
    public Task<AffiliateLink?> TrackAsync(Guid id, CancellationToken cancellationToken) =>
        context.AffiliateLinks.SingleOrDefaultAsync(link => link.Id == id, cancellationToken);

    public Task<AffiliateLink?> ReadAsync(Guid id, CancellationToken cancellationToken) =>
        context.AffiliateLinks.AsNoTracking().SingleOrDefaultAsync(link => link.Id == id, cancellationToken);

    public Task<List<AffiliateLink>> PageAsync(AffiliateListFilter filter, int take, CancellationToken cancellationToken)
    {
        var rows = context.AffiliateLinks.AsNoTracking();

        if (filter.State is { } state)
        {
            rows = rows.Where(link => link.State == state);
        }

        if (filter.Kind is { } kind)
        {
            rows = rows.Where(link => link.SubjectKind == kind);
        }

        if (filter.Words is { } words)
        {
            // The name of what it is for, or of what that has since been merged into: an editor looks for the word on
            // the card.
            rows = rows.Where(link => link.Product.Contains(words)
                || link.Retailer.Contains(words)
                || context.CatalogSubjects.Any(subject => subject.Id == link.SubjectId
                    && (subject.Name.Contains(words)
                        || context.CatalogSubjects.Any(survivor =>
                            survivor.Id == subject.MergedIntoId && survivor.Name.Contains(words)))));
        }

        if (filter.After is { } after)
        {
            rows = rows.Where(link => link.UpdatedAt < after.At
                || (link.UpdatedAt == after.At && link.Id.CompareTo(after.Id) > 0));
        }

        return rows
            .OrderByDescending(link => link.UpdatedAt)
            .ThenBy(link => link.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<List<AffiliateLink>> ActiveAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        context.AffiliateLinks.AsNoTracking()
            .Where(link => link.State == AffiliateLinkStates.Active && ids.Contains(link.Id))
            .ToListAsync(cancellationToken);

    public Task<List<AffiliateLink>> ActiveForAsync(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken) =>
        context.AffiliateLinks.AsNoTracking()
            .Where(link => link.State == AffiliateLinkStates.Active && subjectIds.Contains(link.SubjectId))
            .ToListAsync(cancellationToken);

    public void Add(AffiliateLink link) => context.AffiliateLinks.Add(link);
}
