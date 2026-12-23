using Microsoft.EntityFrameworkCore;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Data;

/// <summary>What a live token opens, read before its holder is in the household.</summary>
internal sealed record HeldInvitation(
    Guid Id, Guid HouseholdId, string Slug, string HouseholdName, string? OwnerName, DateTimeOffset ExpiresAt);

internal enum JoinOutcome
{
    Joined,

    /// <summary>Somebody used it, or the owner cancelled it, between the read and the write.</summary>
    Gone,

    Full,

    /// <summary>The account asking no longer exists.</summary>
    AccountErased,
}

internal enum AddOutcome
{
    Added,

    /// <summary>The caller handed the household over between the read and the write.</summary>
    NotOwner,

    /// <summary>Another request of the caller's took the last of the day's allowance.</summary>
    Exhausted,
}

/// <summary>How many invitations an account has made lately, and when the oldest of them stops counting.</summary>
internal sealed record InvitationTally(int Made, DateTimeOffset? OldestMadeAt);

internal interface IInvitationRepository
{
    /// <summary>
    /// The invitation a token opens, if it is still good. Read outside the household filter, because its holder is not in
    /// the household yet: the hash of 256 random bits is what admits them to this one row.
    /// </summary>
    Task<HeldInvitation?> FindHeldAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The household's waiting invitations, newest first.</summary>
    Task<List<HouseholdInvitation>> WaitingAsync(Guid householdId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<InvitationTally> TallyAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    void Add(HouseholdInvitation invitation, InvitationMade made);

    Task<bool> CancelAsync(Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken);

    Task CancelAllAsync(Guid householdId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Uses the invitation up. False when somebody already has, or it is no longer good.</summary>
    Task<bool> TryUseAsync(Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Deletes a batch of what is past its use, in every household. How many rows went.</summary>
    Task<int> SweepAsync(DateTimeOffset now, DateTimeOffset countedSince, int batch, CancellationToken cancellationToken);
}

internal sealed class InvitationRepository(HouseholdDbContext context) : IInvitationRepository
{
    public async Task<HeldInvitation?> FindHeldAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        await (
            from invitation in context.HouseholdInvitations.IgnoreQueryFilters().AsNoTracking()
            join household in context.Households.IgnoreQueryFilters().AsNoTracking() on invitation.HouseholdId equals household.Id
            join owner in context.HouseholdMembers.IgnoreQueryFilters().AsNoTracking()
                on new { invitation.HouseholdId, Role = HouseholdRoles.Owner } equals new { owner.HouseholdId, owner.Role }
            where invitation.TokenHash == tokenHash
                && invitation.AcceptedAt == null && invitation.CancelledAt == null && invitation.ExpiresAt > now
            select new HeldInvitation(
                invitation.Id, household.Id, household.Slug, household.Name, owner.DisplayName, invitation.ExpiresAt))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public Task<List<HouseholdInvitation>> WaitingAsync(
        Guid householdId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.HouseholdInvitations.AsNoTracking()
            .Where(invitation => invitation.HouseholdId == householdId
                && invitation.AcceptedAt == null && invitation.CancelledAt == null && invitation.ExpiresAt > now)
            .OrderByDescending(invitation => invitation.CreatedAt).ThenByDescending(invitation => invitation.Id)
            .ToListAsync(cancellationToken);

    public async Task<InvitationTally> TallyAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var made = await context.InvitationsMade.AsNoTracking()
            .Where(row => row.AccountId == accountId && row.MadeAt > since)
            .OrderBy(row => row.MadeAt)
            .Select(row => row.MadeAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new InvitationTally(made.Count, made.Count == 0 ? null : made[0]);
    }

    public void Add(HouseholdInvitation invitation, InvitationMade made)
    {
        context.HouseholdInvitations.Add(invitation);
        context.InvitationsMade.Add(made);
    }

    public async Task<bool> CancelAsync(Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await CancelAsync(
            context.HouseholdInvitations.Where(invitation => invitation.Id == invitationId && invitation.ExpiresAt > now),
            now, cancellationToken).ConfigureAwait(false) == 1;

    public Task CancelAllAsync(Guid householdId, DateTimeOffset now, CancellationToken cancellationToken) =>
        CancelAsync(
            context.HouseholdInvitations.Where(invitation => invitation.HouseholdId == householdId), now, cancellationToken);

    /// <summary>The address goes with the invitation's use: there is nobody left to tell it apart for.</summary>
    private static Task<int> CancelAsync(
        IQueryable<HouseholdInvitation> chosen, DateTimeOffset now, CancellationToken cancellationToken) =>
        chosen
            .Where(invitation => invitation.AcceptedAt == null && invitation.CancelledAt == null)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(invitation => invitation.CancelledAt, now)
                    .SetProperty(invitation => invitation.InvitedEmail, (string?)null),
                cancellationToken);

    public async Task<bool> TryUseAsync(Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.HouseholdInvitations
            .Where(invitation => invitation.Id == invitationId
                && invitation.AcceptedAt == null && invitation.CancelledAt == null && invitation.ExpiresAt > now)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(invitation => invitation.AcceptedAt, now)
                    .SetProperty(invitation => invitation.InvitedEmail, (string?)null),
                cancellationToken).ConfigureAwait(false) == 1;

    public async Task<int> SweepAsync(
        DateTimeOffset now, DateTimeOffset countedSince, int batch, CancellationToken cancellationToken) =>
        await context.HouseholdInvitations.IgnoreQueryFilters()
            .Where(invitation => invitation.ExpiresAt <= now)
            .OrderBy(invitation => invitation.ExpiresAt).Take(batch)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false)
        + await context.InvitationsMade.IgnoreQueryFilters()
            .Where(made => made.MadeAt <= countedSince)
            .OrderBy(made => made.MadeAt).Take(batch)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Invitations: made by the owner, used once by whoever opens one first, and gone within a week.</summary>
internal interface IInvitationDataLayer
{
    Task<HeldInvitation?> FindHeldAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<HouseholdInvitation>> WaitingAsync(Guid householdId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<InvitationTally> TallyAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the invitation, having asked again under the household's row whether the caller is still its owner and
    /// still has some of the day's allowance.
    /// </summary>
    Task<AddOutcome> AddAsync(
        HouseholdScope scope, HouseholdInvitation invitation, DateTimeOffset countedSince, int maxInvitations,
        CancellationToken cancellationToken);

    Task<bool> CancelAsync(Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Puts <paramref name="member"/> in the household, using the invitation up, in one transaction. The household must
    /// have been entered.
    /// </summary>
    Task<JoinOutcome> JoinAsync(HeldInvitation invitation, HouseholdMember member, int maxMembers, CancellationToken cancellationToken);

    Task<int> SweepAsync(DateTimeOffset now, DateTimeOffset countedSince, int batch, CancellationToken cancellationToken);
}

internal sealed class InvitationDataLayer(
    HouseholdDbContext context,
    IInvitationRepository invitations,
    IHouseholdRepository households,
    IHouseholdTransactions transactions) : IInvitationDataLayer
{
    public Task<HeldInvitation?> FindHeldAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        invitations.FindHeldAsync(tokenHash, now, cancellationToken);

    public async Task<IReadOnlyList<HouseholdInvitation>> WaitingAsync(
        Guid householdId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await invitations.WaitingAsync(householdId, now, cancellationToken).ConfigureAwait(false);

    public Task<InvitationTally> TallyAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        invitations.TallyAsync(accountId, since, cancellationToken);

    public async Task<AddOutcome> AddAsync(
        HouseholdScope scope, HouseholdInvitation invitation, DateTimeOffset countedSince, int maxInvitations,
        CancellationToken cancellationToken)
    {
        var outcome = AddOutcome.NotOwner;
        await transactions.RunAsync(async ct =>
        {
            outcome = AddOutcome.NotOwner;

            // Under the household's row, so a hand-over cannot cancel everything waiting and miss this one.
            if (!await households.LockAsync(scope.HouseholdId, ct).ConfigureAwait(false)
                || !(await households.MembersAsync(scope.HouseholdId, ct).ConfigureAwait(false))
                    .Any(member => member.Id == scope.MemberId && member.Role == HouseholdRoles.Owner))
            {
                return false;
            }

            if ((await invitations.TallyAsync(scope.AccountId, countedSince, ct).ConfigureAwait(false)).Made >= maxInvitations)
            {
                outcome = AddOutcome.Exhausted;
                return false;
            }

            invitations.Add(invitation, new InvitationMade
            {
                Id = Guid.CreateVersion7(invitation.CreatedAt),
                AccountId = scope.AccountId,
                MadeAt = invitation.CreatedAt,
            });
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            outcome = AddOutcome.Added;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public Task<bool> CancelAsync(Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken) =>
        invitations.CancelAsync(invitationId, now, cancellationToken);

    public async Task<JoinOutcome> JoinAsync(
        HeldInvitation invitation, HouseholdMember member, int maxMembers, CancellationToken cancellationToken)
    {
        var outcome = JoinOutcome.Gone;
        try
        {
            await transactions.RunAsync(async ct =>
            {
                outcome = await TryJoinAsync(invitation, member, maxMembers, ct).ConfigureAwait(false);
                return outcome is JoinOutcome.Joined;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // The same person, on two invitations at once: the unique index let one of them.
            context.ChangeTracker.Clear();
            if (!await IsInAsync(member, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            return JoinOutcome.Joined;
        }

        // Pressed twice, the second finds the invitation used, by the first.
        return outcome is JoinOutcome.Gone && await IsInAsync(member, cancellationToken).ConfigureAwait(false)
            ? JoinOutcome.Joined
            : outcome;
    }

    private async Task<bool> IsInAsync(HouseholdMember member, CancellationToken cancellationToken) =>
        (await households.MembersAsync(member.HouseholdId, cancellationToken).ConfigureAwait(false))
            .Any(row => row.AccountId == member.AccountId);

    private async Task<JoinOutcome> TryJoinAsync(
        HeldInvitation invitation, HouseholdMember member, int maxMembers, CancellationToken cancellationToken)
    {
        // The household's row before the invitation's, as every other change here takes them, so no two can deadlock.
        if (!await households.TryTakePlaceAsync(member.HouseholdId, maxMembers, cancellationToken).ConfigureAwait(false))
        {
            return await households.ReadAsync(member.HouseholdId, cancellationToken).ConfigureAwait(false) is null
                ? JoinOutcome.Gone
                : JoinOutcome.Full;
        }

        if (!await invitations.TryUseAsync(invitation.Id, member.JoinedAt, cancellationToken).ConfigureAwait(false))
        {
            return JoinOutcome.Gone;
        }

        households.Add(member);
        households.Record(
            member.HouseholdId, HouseholdActivityKinds.Joined, member.AccountId, member.AccountId, member.JoinedAt);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return await households.IsErasedAsync(member.AccountId, cancellationToken).ConfigureAwait(false)
            ? JoinOutcome.AccountErased
            : JoinOutcome.Joined;
    }

    public Task<int> SweepAsync(
        DateTimeOffset now, DateTimeOffset countedSince, int batch, CancellationToken cancellationToken) =>
        invitations.SweepAsync(now, countedSince, batch, cancellationToken);
}
