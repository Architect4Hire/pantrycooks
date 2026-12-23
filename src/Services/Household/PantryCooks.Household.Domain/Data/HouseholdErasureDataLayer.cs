using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Household.Contracts;
using PantryCooks.Household.Domain.Managers.Households;

namespace PantryCooks.Household.Domain.Data;

/// <summary>Household's part of an account's deletion (PC-53, PC-411).</summary>
internal interface IHouseholdErasureDataLayer
{
    /// <summary>
    /// Deletes everything the account has here, passes on what it owned, and publishes Household's answer, all in the
    /// consumer host's transaction, so Identity is told only if the erasure committed.
    /// </summary>
    /// <returns>How many households the account was in.</returns>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

/// <remarks>
/// It reads across households, because the person was in several and nobody is asking: this is the erasure path
/// <c>.claude/rules/tenancy.md</c> exempts from the query filters. Every query names the account it is about.
/// </remarks>
internal sealed class HouseholdErasureDataLayer(HouseholdDbContext context, IOutbox outbox, IClock clock)
    : IHouseholdErasureDataLayer
{
    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        context.ErasingAccount = true;
        try
        {
            // First, so everything that adds a row for this account from here on sees it and stops
            // (IHouseholdRepository.IsErasedAsync).
            if (!await context.HouseholdAccountErasures.AnyAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false))
            {
                context.HouseholdAccountErasures.Add(new HouseholdAccountErasure { AccountId = accountId, ErasedAt = clock.UtcNow });
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            // Waits for anything that got past the tombstone and has not committed yet, so the read below sees it. An
            // update, because with read-committed snapshot on a read would not wait.
            await context.HouseholdMembers.IgnoreQueryFilters()
                .Where(member => member.AccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(member => member.JoinedAt, member => member.JoinedAt), cancellationToken)
                .ConfigureAwait(false);

            var households = await context.HouseholdMembers.IgnoreQueryFilters().AsNoTracking()
                .Where(member => member.AccountId == accountId)
                .OrderBy(member => member.HouseholdId)
                .Select(member => member.HouseholdId)
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            foreach (var householdId in households)
            {
                await TakeOutAsync(householdId, accountId, cancellationToken).ConfigureAwait(false);
            }

            await context.HouseholdInvitations.IgnoreQueryFilters()
                .Where(invitation => invitation.InvitedByAccountId == accountId)
                .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await context.InvitationsMade.IgnoreQueryFilters()
                .Where(made => made.AccountId == accountId)
                .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

            await context.HouseholdActivity.IgnoreQueryFilters()
                .Where(activity => activity.SubjectAccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(activity => activity.SubjectAccountId, (Guid?)null), cancellationToken)
                .ConfigureAwait(false);
            await context.HouseholdActivity.IgnoreQueryFilters()
                .Where(activity => activity.ActorAccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(activity => activity.ActorAccountId, (Guid?)null), cancellationToken)
                .ConfigureAwait(false);

            // A line on a list outlives whoever added or ticked it, as a household outlives one of its people.
            await context.ShoppingListLines.IgnoreQueryFilters()
                .Where(line => line.AddedByAccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(line => line.AddedByAccountId, (Guid?)null), cancellationToken)
                .ConfigureAwait(false);
            await context.ShoppingListLines.IgnoreQueryFilters()
                .Where(line => line.CheckedByAccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(line => line.CheckedByAccountId, (Guid?)null), cancellationToken)
                .ConfigureAwait(false);

            // A planned meal outlives whoever planned it, as a line on a list does (MP-01, RP.5.8).
            await context.MealPlanSlots.IgnoreQueryFilters()
                .Where(slot => slot.AddedByAccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(slot => slot.AddedByAccountId, (Guid?)null), cancellationToken)
                .ConfigureAwait(false);

            await context.MealPlanMarkers.IgnoreQueryFilters()
                .Where(marker => marker.MarkedByAccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(marker => marker.MarkedByAccountId, (Guid?)null), cancellationToken)
                .ConfigureAwait(false);

            await AdminAuditDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);
            await TransportDataErasure.EraseAccountAsync(context, accountId.ToString(), cancellationToken).ConfigureAwait(false);
            await AnalyticsDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);

            outbox.Enqueue(new AccountDataErasedV1(accountId.ToString(), clock.UtcNow));
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return households.Count;
        }
        finally
        {
            context.ErasingAccount = false;
        }
    }

    /// <summary>
    /// Takes the person out of one household. With nobody left it goes too, which is what happens to every personal one;
    /// where they owned it, it passes to whoever has been in it longest, because the person who would choose is gone.
    /// </summary>
    private async Task TakeOutAsync(Guid householdId, Guid accountId, CancellationToken cancellationToken)
    {
        var household = context.Households.IgnoreQueryFilters().Where(root => root.Id == householdId);
        await household
            .ExecuteUpdateAsync(set => set.SetProperty(root => root.MemberCount, root => root.MemberCount - 1), cancellationToken)
            .ConfigureAwait(false);

        var members = context.HouseholdMembers.IgnoreQueryFilters().Where(member => member.HouseholdId == householdId);
        await members.Where(member => member.AccountId == accountId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        var left = await members.AsNoTracking()
            .OrderBy(member => member.JoinedAt).ThenBy(member => member.Id)
            .Select(member => new { member.Id, member.AccountId, member.Role })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (left.Count == 0)
        {
            await household.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        if (left.Any(member => member.Role == HouseholdRoles.Owner))
        {
            return;
        }

        var heir = left[0];
        await members.Where(member => member.Id == heir.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(member => member.Role, HouseholdRoles.Owner), cancellationToken)
            .ConfigureAwait(false);

        var now = clock.UtcNow;
        context.HouseholdActivity.Add(new HouseholdActivity
        {
            Id = Guid.CreateVersion7(now),
            HouseholdId = householdId,
            Kind = HouseholdActivityKinds.Inherited,
            SubjectAccountId = heir.AccountId,
            At = now,
        });
    }
}
