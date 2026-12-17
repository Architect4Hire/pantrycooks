using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Domain.Business;

/// <summary>
/// What a block may be (CM-13, RP.3.10): whom one can block, what it is named by, and how many. The rows are the
/// data layer's; the rules are here.
/// </summary>
/// <remarks>
/// Blocking and unblocking answer nothing but success, and the account's own list is the read: a block is membership
/// of a set, so the write says only that the set is as asked and a retry whose answer was lost costs nothing
/// (<c>.claude/rules/api-contract.md</c>, "Resource conventions").
/// </remarks>
internal interface IBlockBusiness
{
    /// <summary>Blocks the cook a handle names, for this account.</summary>
    Task<OperationResult<bool>> BlockAsync(Guid accountId, string? handle, CancellationToken cancellationToken);

    /// <summary>Unblocks them.</summary>
    Task<OperationResult<bool>> UnblockAsync(Guid accountId, string? handle, CancellationToken cancellationToken);

    /// <summary>One page of the cooks this account blocks, newest first.</summary>
    Task<OperationResult<MyBlocksPageServiceModel>> ReadAsync(
        Guid accountId, string? cursor, int? limit, CancellationToken cancellationToken);
}

internal sealed class BlockBusiness(IBlockDataLayer blocks) : IBlockBusiness
{
    public async Task<OperationResult<bool>> BlockAsync(
        Guid accountId, string? handle, CancellationToken cancellationToken)
    {
        // A handle that could never be one answers as a cook nobody has: a route that told them apart would answer
        // two different ways about which handles exist.
        if (ProfileHandles.Read(handle) is not { } folded)
        {
            return NotFound();
        }

        var written = await blocks.BlockAsync(accountId, folded, cancellationToken).ConfigureAwait(false);

        if (written is not BlockWriteOutcome.Written)
        {
            return Refused(written);
        }

        return true;
    }

    public async Task<OperationResult<bool>> UnblockAsync(
        Guid accountId, string? handle, CancellationToken cancellationToken)
    {
        if (ProfileHandles.Read(handle) is not { } folded)
        {
            return NotFound();
        }

        var written = await blocks.UnblockAsync(accountId, folded, cancellationToken).ConfigureAwait(false);

        if (written is not BlockWriteOutcome.Written)
        {
            return Refused(written);
        }

        return true;
    }

    public async Task<OperationResult<MyBlocksPageServiceModel>> ReadAsync(
        Guid accountId, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        if (limit is { } size && (size < 1 || size > ReportPaging.MaxPageSize))
        {
            return OperationError.ForField(
                CommunityErrorCodes.BlockInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {ReportPaging.MaxPageSize}.");
        }

        (DateTimeOffset At, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = ReportCursor.Read(cursor);
            if (after is null)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.CursorInvalid,
                    "That is not a cursor this page wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }
        }

        var take = limit ?? ReportPaging.DefaultPageSize;

        var (page, more) = await blocks.ReadAsync(accountId, after, take, cancellationToken).ConfigureAwait(false);

        return new MyBlocksPageServiceModel(
            [.. page.Select(row => new BlockedCookServiceModel(row.Handle, row.DisplayName, row.BlockedAt))],
            more ? ReportCursor.Write(page[^1].BlockedAt, page[^1].ProfileId) : null);
    }

    private static OperationError NotFound() => OperationError.Of(
        CommunityErrorCodes.BlockCookNotFound, "There is no such cook.");

    private static OperationError Refused(BlockWriteOutcome outcome) => outcome switch
    {
        BlockWriteOutcome.CookNotFound => NotFound(),

        BlockWriteOutcome.Own => OperationError.ForField(
            CommunityErrorCodes.BlockOwn,
            "That is you.",
            "handle",
            "Block somebody else."),

        _ => OperationError.ForField(
            CommunityErrorCodes.BlockTooMany,
            "You have blocked as many cooks as PantryCooks holds for one account.",
            "handle",
            "Unblock somebody first."),
    };
}
