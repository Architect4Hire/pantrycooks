using Microsoft.EntityFrameworkCore;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The blocks' EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>, CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// <b>One place answers "whose content is hidden from this reader".</b> Every public read of Community's own content
/// asks it the same question, so the rule lives here rather than being a predicate copied into the reviews', the
/// gallery's and the profile's queries — three copies would be three answers waiting to disagree.
/// </remarks>
internal interface IBlockRepository
{
    /// <summary>
    /// Whether <paramref name="viewer"/> and <paramref name="other"/> are blocked from each other, whichever of them
    /// wrote the row.
    /// </summary>
    /// <remarks>
    /// Mutual in effect: "a blocked account sees none of the blocker's content"
    /// (<c>.claude/rules/community.md</c>), and nobody wants to go on reading the person they blocked. The row stays
    /// directional, because unblocking is the blocker's alone.
    /// </remarks>
    Task<bool> IsHiddenAsync(Guid viewer, Guid other, CancellationToken cancellationToken);

    /// <summary>
    /// Every account whose content is hidden from <paramref name="viewer"/>, both directions in one set: what a page
    /// of reviews or of gallery cards is filtered by, asked once per read rather than once per row.
    /// </summary>
    Task<HashSet<Guid>> HiddenFromAsync(Guid viewer, CancellationToken cancellationToken);

    /// <summary>Whether this account already blocks that one.</summary>
    Task<bool> ExistsAsync(Guid blocker, Guid blocked, CancellationToken cancellationToken);

    /// <summary>How many cooks this account blocks, which the ceiling is counted from.</summary>
    Task<int> CountAsync(Guid blocker, CancellationToken cancellationToken);

    /// <summary>Adds a block, in the caller's transaction.</summary>
    void Add(AccountBlock block);

    /// <summary>Removes one; answers how many rows went (one, or none).</summary>
    Task<int> RemoveAsync(Guid blocker, Guid blocked, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the cooks this account blocks, newest first, with each one's handle and the name a moderator
    /// passed; one more than asked for, so the next cursor is written only when there really is a next page.
    /// </summary>
    Task<List<BlockedCookRecord>> PageAsync(
        Guid blocker, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes every block naming <paramref name="accountId"/>, whichever side of it. Answers how many rows went.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class BlockRepository(CommunityDbContext context) : IBlockRepository
{
    public Task<bool> IsHiddenAsync(Guid viewer, Guid other, CancellationToken cancellationToken) =>
        context.AccountBlocks.AsNoTracking().AnyAsync(
            block => (block.BlockerAccountId == viewer && block.BlockedAccountId == other)
                || (block.BlockerAccountId == other && block.BlockedAccountId == viewer),
            cancellationToken);

    public async Task<HashSet<Guid>> HiddenFromAsync(Guid viewer, CancellationToken cancellationToken)
    {
        var hidden = await context.AccountBlocks.AsNoTracking()
            .Where(block => block.BlockerAccountId == viewer || block.BlockedAccountId == viewer)
            .Select(block => block.BlockerAccountId == viewer ? block.BlockedAccountId : block.BlockerAccountId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. hidden];
    }

    public Task<bool> ExistsAsync(Guid blocker, Guid blocked, CancellationToken cancellationToken) =>
        context.AccountBlocks.AsNoTracking().AnyAsync(
            block => block.BlockerAccountId == blocker && block.BlockedAccountId == blocked, cancellationToken);

    public Task<int> CountAsync(Guid blocker, CancellationToken cancellationToken) =>
        context.AccountBlocks.AsNoTracking().CountAsync(
            block => block.BlockerAccountId == blocker, cancellationToken);

    public void Add(AccountBlock block) => context.AccountBlocks.Add(block);

    public Task<int> RemoveAsync(Guid blocker, Guid blocked, CancellationToken cancellationToken) =>
        context.AccountBlocks
            .Where(block => block.BlockerAccountId == blocker && block.BlockedAccountId == blocked)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task<List<BlockedCookRecord>> PageAsync(
        Guid blocker, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        // The handle and the name come from the blocked account's own profile, which is where every name on
        // PantryCooks is read from (PC-348). A private profile is named here as a public one is: this is a list its
        // own owner reads of people they chose, and the name is the one thing a private profile still shows.
        //
        // The page is ordered by the instant and then by the *profile's* id, which is Community's own, and never by
        // the blocked account id: a cursor is opaque to a reader but it is still characters in their hands, and an
        // account id has no business travelling in one (.claude/rules/api-contract.md, "Shapes").
        var rows = context.AccountBlocks.AsNoTracking()
            .Where(block => block.BlockerAccountId == blocker)
            .Join(
                context.Profiles.AsNoTracking(),
                block => block.BlockedAccountId,
                profile => profile.AccountId,
                (block, profile) => new { block, profile.Handle, profile.PublishedDisplayName, profile.Id });

        if (after is { } cursor)
        {
            rows = rows.Where(row =>
                row.block.BlockedAt < cursor.At
                || (row.block.BlockedAt == cursor.At && row.Id.CompareTo(cursor.Id) > 0));
        }

        var page = await rows
            .OrderByDescending(row => row.block.BlockedAt)
            .ThenBy(row => row.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. page.Select(row =>
            new BlockedCookRecord(row.Id, row.Handle, row.PublishedDisplayName, row.block.BlockedAt))];
    }

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        // Both directions. A block is a setting of the blocker's, so it goes with them as every other setting does;
        // and a block against an account that no longer exists would hide content that no longer has an author.
        context.AccountBlocks
            .Where(block => block.BlockerAccountId == accountId || block.BlockedAccountId == accountId)
            .ExecuteDeleteAsync(cancellationToken);
}
