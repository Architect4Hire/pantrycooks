using Microsoft.EntityFrameworkCore;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>
/// The contributors' EF Core queries and writes, and nothing else (ED-09, RP.4.3,
/// <c>.claude/rules/backend.md</c>).
/// </summary>
/// <remarks>
/// A contributor's page is an editorial item of kind <c>contributor</c> with a body hanging off it, so every query
/// here joins the two and every one of them says <c>Kind == contributor</c>: a piece of another kind read as a
/// contributor would be an article drawn as somebody's name.
/// </remarks>
internal interface IContributorRepository
{
    /// <summary>One contributor's body, tracked, for a write.</summary>
    Task<EditorialContributor?> FindBodyAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>One contributor, untracked, whatever state their page is in.</summary>
    Task<ContributorRow?> ReadAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>
    /// The contributor whose published page is read at that address, or null. The <b>one</b> read the public route
    /// makes: a page the desk has not published is not a page.
    /// </summary>
    Task<ContributorRow?> ReadPublishedAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the desk's contributors, newest change first; one more than asked for, so the next cursor is
    /// written only when there really is a next page.
    /// </summary>
    Task<List<ContributorRow>> PageAsync(
        string? state, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Adds a contributor's body, in the caller's transaction.</summary>
    void Add(EditorialContributor contributor);

    /// <summary>
    /// Which of <paramref name="itemIds"/> are contributors' pages. What a byline is checked against: an id naming
    /// an article, or nothing at all, is refused rather than printed as a name.
    /// </summary>
    Task<List<Guid>> ContributorIdsAsync(IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>
    /// The bylines of <paramref name="itemIds"/>, in reading order, with what the desk last wrote on each
    /// contributor's page. <b>One query for a whole page of pieces</b>, never one per piece (PC-348's rule).
    /// </summary>
    Task<List<BylineRow>> BylinesAsync(IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>The byline rows of one piece, tracked, so a save can replace them.</summary>
    Task<List<EditorialByline>> FindBylineAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>Removes byline rows, in the caller's transaction.</summary>
    void RemoveByline(IEnumerable<EditorialByline> rows);

    /// <summary>Adds byline rows, in the caller's transaction.</summary>
    void AddByline(IEnumerable<EditorialByline> rows);

    /// <summary>
    /// Clears a deleted account from every contributor page it was linked to. The page stays and loses the account
    /// (<c>AccountErasure.Anonymize</c>): the desk published it and the desk answers for it.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class ContributorRepository(EditorialDbContext context) : IContributorRepository
{
    public Task<EditorialContributor?> FindBodyAsync(Guid itemId, CancellationToken cancellationToken) =>
        context.Contributors.SingleOrDefaultAsync(body => body.ItemId == itemId, cancellationToken);

    public Task<ContributorRow?> ReadAsync(Guid itemId, CancellationToken cancellationToken) =>
        Joined(context.EditorialItems.AsNoTracking().Where(item => item.Id == itemId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<ContributorRow?> ReadPublishedAsync(string slug, CancellationToken cancellationToken) =>
        Joined(context.EditorialItems
                .AsNoTracking()
                .Where(item => item.Slug == slug && item.State == EditorialStates.Published))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<List<ContributorRow>> PageAsync(
        string? state, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var rows = context.EditorialItems.AsNoTracking();

        if (state is not null)
        {
            rows = rows.Where(item => item.State == state);
        }

        if (after is { } cursor)
        {
            rows = rows.Where(item =>
                item.UpdatedAt < cursor.At || (item.UpdatedAt == cursor.At && item.Id.CompareTo(cursor.Id) > 0));
        }

        return Joined(rows, take).ToListAsync(cancellationToken);
    }

    public void Add(EditorialContributor contributor) => context.Contributors.Add(contributor);

    public Task<List<Guid>> ContributorIdsAsync(
        IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken) =>
        context.EditorialItems
            .AsNoTracking()
            .Where(item => item.Kind == EditorialKinds.Contributor && itemIds.Contains(item.Id))
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);

    public Task<List<BylineRow>> BylinesAsync(
        IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken) =>
        (from byline in context.Bylines.AsNoTracking()
         join item in context.EditorialItems.AsNoTracking() on byline.ContributorItemId equals item.Id
         where itemIds.Contains(byline.ItemId)
         orderby byline.ItemId, byline.Position
         select new BylineRow(
             byline.ItemId, byline.ContributorItemId, byline.Position, item.Slug, item.Title, item.State))
        .ToListAsync(cancellationToken);

    public Task<List<EditorialByline>> FindBylineAsync(Guid itemId, CancellationToken cancellationToken) =>
        context.Bylines.Where(byline => byline.ItemId == itemId).ToListAsync(cancellationToken);

    public void RemoveByline(IEnumerable<EditorialByline> rows) => context.Bylines.RemoveRange(rows);

    public void AddByline(IEnumerable<EditorialByline> rows) => context.Bylines.AddRange(rows);

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Contributors
            .Where(body => body.AccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(body => body.AccountId, (Guid?)null), cancellationToken);

    /// <summary>
    /// A contributor's page and the body hanging off it, newest change first. Every read goes through this, so none
    /// of them can forget that only an item of kind <c>contributor</c> is one.
    /// </summary>
    /// <remarks>
    /// The narrowing happens on the <see cref="EditorialItem"/> before the two are joined, and the order is applied
    /// after: a <c>where</c> or an <c>orderby</c> over the projected row is not a query the provider can translate,
    /// and <c>take</c> inside a joined subquery is not an order the outer query keeps.
    /// </remarks>
    private IQueryable<ContributorRow> Joined(IQueryable<EditorialItem> items, int? take = null)
    {
        var pages = items.Where(item => item.Kind == EditorialKinds.Contributor);

        if (take is { } rows)
        {
            pages = pages.OrderByDescending(item => item.UpdatedAt).ThenBy(item => item.Id).Take(rows);
        }

        return from item in pages
               join body in context.Contributors.AsNoTracking() on item.Id equals body.ItemId
               orderby item.UpdatedAt descending, item.Id
               select new ContributorRow(item, body);
    }
}
