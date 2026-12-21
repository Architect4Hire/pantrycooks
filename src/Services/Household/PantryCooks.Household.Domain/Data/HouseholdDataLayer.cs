using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Data;

internal enum LeaveOutcome
{
    /// <summary>They are out, and the household goes on.</summary>
    Left,

    /// <summary>They were the last one in it, so the household is gone.</summary>
    Closed,

    /// <summary>They own it and other people are in it.</summary>
    MustHandOver,
}

/// <summary>
/// Households and who belongs to them. Every change to who belongs takes the household's row first, so two of them
/// cannot interleave, and writes its <see cref="HouseholdActivity"/> in the same transaction.
/// </summary>
internal interface IHouseholdDataLayer
{
    Task<HouseholdScope?> FindScopeAsync(string slug, Guid accountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<HouseholdSummaryServiceModel>> ListOwnAsync(Guid accountId, CancellationToken cancellationToken);

    Task<(HouseholdRoot Household, IReadOnlyList<HouseholdMember> Members)?> ReadAsync(
        Guid householdId, CancellationToken cancellationToken);

    /// <summary>Creates a household with one person in it, its owner. False when that account has been erased.</summary>
    Task<bool> CreateAsync(HouseholdRoot household, HouseholdMember owner, CancellationToken cancellationToken);

    /// <summary>Gives the account its personal household unless it has one. False when the account has been erased.</summary>
    Task<bool> EnsurePersonalAsync(HouseholdRoot household, HouseholdMember owner, CancellationToken cancellationToken);

    Task<bool> RenameAsync(HouseholdScope scope, int version, string name, CancellationToken cancellationToken);

    Task<bool> RenameMemberAsync(HouseholdScope scope, string name, CancellationToken cancellationToken);

    /// <summary>False when the household has no such ordinary member.</summary>
    Task<bool> RemoveMemberAsync(HouseholdScope scope, Guid memberId, CancellationToken cancellationToken);

    /// <summary>
    /// Makes another member the owner and the caller a member, and cancels what the caller had invited: an invitation is
    /// the owner's to make. False, and nothing changed, when there is no such member.
    /// </summary>
    Task<bool> HandOverAsync(HouseholdScope scope, Guid memberId, CancellationToken cancellationToken);

    Task<LeaveOutcome> LeaveAsync(HouseholdScope scope, CancellationToken cancellationToken);
}

internal sealed class HouseholdDataLayer(
    HouseholdDbContext context,
    IHouseholdRepository households,
    IInvitationRepository invitations,
    IHouseholdTransactions transactions,
    IClock clock) : IHouseholdDataLayer
{
    public Task<HouseholdScope?> FindScopeAsync(string slug, Guid accountId, CancellationToken cancellationToken) =>
        households.FindScopeAsync(slug, accountId, cancellationToken);

    public async Task<IReadOnlyList<HouseholdSummaryServiceModel>> ListOwnAsync(
        Guid accountId, CancellationToken cancellationToken) =>
        await households.ListOwnAsync(accountId, cancellationToken).ConfigureAwait(false);

    public async Task<(HouseholdRoot Household, IReadOnlyList<HouseholdMember> Members)?> ReadAsync(
        Guid householdId, CancellationToken cancellationToken) =>
        await households.ReadAsync(householdId, cancellationToken).ConfigureAwait(false) is { } household
            ? (household, await households.MembersAsync(householdId, cancellationToken).ConfigureAwait(false))
            : null;

    public Task<bool> CreateAsync(HouseholdRoot household, HouseholdMember owner, CancellationToken cancellationToken) =>
        transactions.RunAsync(async ct =>
        {
            households.Add(household);
            households.Add(owner);
            households.Record(
                household.Id, HouseholdActivityKinds.Created, owner.AccountId, owner.AccountId, household.CreatedAt);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            return !await households.IsErasedAsync(owner.AccountId, ct).ConfigureAwait(false);
        }, cancellationToken);

    public async Task<bool> EnsurePersonalAsync(
        HouseholdRoot household, HouseholdMember owner, CancellationToken cancellationToken)
    {
        if (await HasPersonalAsync(owner.AccountId, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        try
        {
            return await CreateAsync(household, owner, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // The event and the first read, or two tabs, made it at once: the unique index let one of them.
            context.ChangeTracker.Clear();
            if (await HasPersonalAsync(owner.AccountId, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }

            throw;
        }
    }

    public Task<bool> RenameAsync(HouseholdScope scope, int version, string name, CancellationToken cancellationToken) =>
        households.RenameAsync(scope.HouseholdId, version, name, cancellationToken);

    public Task<bool> RenameMemberAsync(HouseholdScope scope, string name, CancellationToken cancellationToken) =>
        households.RenameMemberAsync(scope.MemberId, name, cancellationToken);

    public Task<bool> RemoveMemberAsync(HouseholdScope scope, Guid memberId, CancellationToken cancellationToken) =>
        TakeOutAsync(scope, memberId, HouseholdActivityKinds.Removed, cancellationToken);

    public Task<bool> HandOverAsync(HouseholdScope scope, Guid memberId, CancellationToken cancellationToken) =>
        transactions.RunAsync(async ct =>
        {
            // The old owner steps down before the new one steps up: the database allows one at a time.
            if (!await households.LockAsync(scope.HouseholdId, ct).ConfigureAwait(false)
                || !await households.ChangeRoleAsync(
                    scope.MemberId, HouseholdRoles.Owner, HouseholdRoles.Member, ct).ConfigureAwait(false)
                || !await households.ChangeRoleAsync(
                    memberId, HouseholdRoles.Member, HouseholdRoles.Owner, ct).ConfigureAwait(false))
            {
                return false;
            }

            await invitations.CancelAllAsync(scope.HouseholdId, clock.UtcNow, ct).ConfigureAwait(false);

            var heir = (await households.MembersAsync(scope.HouseholdId, ct).ConfigureAwait(false))
                .Single(member => member.Id == memberId);
            households.Record(
                scope.HouseholdId, HouseholdActivityKinds.HandedOver, heir.AccountId, scope.AccountId, clock.UtcNow);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public async Task<LeaveOutcome> LeaveAsync(HouseholdScope scope, CancellationToken cancellationToken)
    {
        if (await households.DeleteIfAloneAsync(scope.HouseholdId, cancellationToken).ConfigureAwait(false))
        {
            return LeaveOutcome.Closed;
        }

        return await TakeOutAsync(scope, scope.MemberId, HouseholdActivityKinds.Left, cancellationToken).ConfigureAwait(false)
            ? LeaveOutcome.Left
            : LeaveOutcome.MustHandOver;
    }

    private Task<bool> TakeOutAsync(HouseholdScope scope, Guid memberId, string kind, CancellationToken cancellationToken) =>
        transactions.RunAsync(async ct =>
        {
            if (!await households.GiveUpPlaceAsync(scope.HouseholdId, ct).ConfigureAwait(false)
                || await households.RemoveMemberAsync(memberId, ct).ConfigureAwait(false) is not { } account)
            {
                return false;
            }

            households.Record(scope.HouseholdId, kind, account, scope.AccountId, clock.UtcNow);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    /// <summary>
    /// Asked without the caller's filter, because the answer is needed in a consumer, where there is no caller. It says
    /// only whether the row exists, for the one account the caller of this layer named.
    /// </summary>
    private Task<bool> HasPersonalAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Households.IgnoreQueryFilters().AnyAsync(household => household.PersonalAccountId == accountId, cancellationToken);
}
