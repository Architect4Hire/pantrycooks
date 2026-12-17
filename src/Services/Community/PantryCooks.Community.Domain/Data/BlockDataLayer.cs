using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The blocks' complete persistence operations, and the transactions they belong in (CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// A block is one row and publishes nothing: no other service holds it, and no figure moves (PC-359). What it costs
/// is a filter on every public read of Community's own content, which is why there is a ceiling on how many one
/// account may hold.
/// </remarks>
internal interface IBlockDataLayer
{
    /// <summary>
    /// Blocks the cook a handle names. Writes nothing unless the answer is <see cref="BlockWriteOutcome.Written"/>;
    /// blocking a cook already blocked is <see cref="BlockWriteOutcome.Written"/> and changes nothing.
    /// </summary>
    Task<BlockWriteOutcome> BlockAsync(Guid blockerAccountId, string handle, CancellationToken cancellationToken);

    /// <summary>
    /// Unblocks them. Unblocking a cook who was not blocked is <see cref="BlockWriteOutcome.Written"/> and changes
    /// nothing, so a retry whose first answer was lost costs nothing.
    /// </summary>
    Task<BlockWriteOutcome> UnblockAsync(Guid blockerAccountId, string handle, CancellationToken cancellationToken);

    /// <summary>One page of the cooks this account blocks, newest first.</summary>
    Task<(IReadOnlyList<BlockedCookRecord> Blocks, bool More)> ReadAsync(
        Guid blockerAccountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Community's part of an account's deletion for its blocks. Answers how many rows went.</summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class BlockDataLayer(
    CommunityDbContext context,
    IBlockRepository blocks,
    IProfileRepository profiles,
    IOptions<CommunityBlockOptions> options,
    IClock clock) : IBlockDataLayer
{
    public async Task<BlockWriteOutcome> BlockAsync(
        Guid blockerAccountId, string handle, CancellationToken cancellationToken)
    {
        // Any handle that names a cook, whatever a moderator has decided about their page: a profile that is public,
        // one that is private, one still waiting and one that was refused all answer alike, and only a handle nobody
        // has taken is not found (PC-361).
        //
        // The answer shape is the point. Resolving only a *passed* profile here would have told a signed-in stranger
        // that the cook at this handle has a page a moderator approved — which is exactly what the public read's 404
        // withholds for a private profile, and exactly what PC-348 keeps a block from saying about a refused one. A
        // handle being taken is already public: the profile write answers `handle_taken` for one.
        var profile = await profiles.FindByHandleAsync(handle, cancellationToken).ConfigureAwait(false);

        if (profile is null)
        {
            return BlockWriteOutcome.CookNotFound;
        }

        if (profile.AccountId == blockerAccountId)
        {
            return BlockWriteOutcome.Own;
        }

        if (await blocks.ExistsAsync(blockerAccountId, profile.AccountId, cancellationToken).ConfigureAwait(false))
        {
            // Already blocked, which is the state asked for. The replace is the operation.
            return BlockWriteOutcome.Written;
        }

        if (await blocks.CountAsync(blockerAccountId, cancellationToken).ConfigureAwait(false)
            >= Math.Max(1, options.Value.MaxBlocks))
        {
            return BlockWriteOutcome.TooManyBlocks;
        }

        blocks.Add(new AccountBlock
        {
            BlockerAccountId = blockerAccountId,
            BlockedAccountId = profile.AccountId,
            BlockedAt = clock.UtcNow,
        });

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Two requests raced and the key refused the second — which is what a key made of the pair is for. The
            // state asked for is the state there is.
            context.ChangeTracker.Clear();
        }

        return BlockWriteOutcome.Written;
    }

    public async Task<BlockWriteOutcome> UnblockAsync(
        Guid blockerAccountId, string handle, CancellationToken cancellationToken)
    {
        // Any profile with that handle, published or not: a cook whose profile a moderator later refused must still
        // be unblockable, or a block would outlive the only name that could undo it.
        var profile = await profiles.FindByHandleAsync(handle, cancellationToken).ConfigureAwait(false);

        if (profile is null)
        {
            return BlockWriteOutcome.CookNotFound;
        }

        if (profile.AccountId == blockerAccountId)
        {
            return BlockWriteOutcome.Own;
        }

        await blocks.RemoveAsync(blockerAccountId, profile.AccountId, cancellationToken).ConfigureAwait(false);

        return BlockWriteOutcome.Written;
    }

    public async Task<(IReadOnlyList<BlockedCookRecord> Blocks, bool More)> ReadAsync(
        Guid blockerAccountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var page = await blocks
            .PageAsync(blockerAccountId, after, take + 1, cancellationToken)
            .ConfigureAwait(false);

        return ([.. page.Take(take)], page.Count > take);
    }

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        blocks.EraseAccountAsync(accountId, cancellationToken);
}
