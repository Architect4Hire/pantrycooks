using Microsoft.EntityFrameworkCore;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Data;

/// <summary>
/// Households and who is in them. Every read and every write here goes through the context's query filters: none of them
/// names a household a request has not entered, except to find the caller's own.
/// </summary>
internal interface IHouseholdRepository
{
    /// <summary>The household at <paramref name="slug"/> as the caller belongs to it, or null when they do not.</summary>
    Task<HouseholdScope?> FindScopeAsync(string slug, Guid accountId, CancellationToken cancellationToken);

    /// <summary>Every household the caller is in, before any is entered.</summary>
    Task<List<HouseholdSummaryServiceModel>> ListOwnAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>The household entered.</summary>
    Task<HouseholdRoot?> ReadAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>Its people, the owner first and then in the order they joined.</summary>
    Task<List<HouseholdMember>> MembersAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the household's row for the rest of the transaction and makes room for one more. False when it is full, or
    /// no longer there.
    /// </summary>
    Task<bool> TryTakePlaceAsync(Guid householdId, int maxMembers, CancellationToken cancellationToken);

    /// <summary>Takes the household's row for the rest of the transaction, with one person fewer.</summary>
    Task<bool> GiveUpPlaceAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>Takes the household's row for the rest of the transaction and changes nothing.</summary>
    Task<bool> LockAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>Changes a member's role, only from <paramref name="from"/>.</summary>
    Task<bool> ChangeRoleAsync(Guid memberId, string from, string to, CancellationToken cancellationToken);

    /// <summary>Takes a person out, only if they are an ordinary member. Their account, or null when there was nobody.</summary>
    Task<Guid?> RemoveMemberAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>Deletes the household and everything in it, only while its one member is the last.</summary>
    Task<bool> DeleteIfAloneAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>Renames the household from <paramref name="version"/>.</summary>
    Task<bool> RenameAsync(Guid householdId, int version, string name, CancellationToken cancellationToken);

    Task<bool> RenameMemberAsync(Guid memberId, string name, CancellationToken cancellationToken);

    void Add(HouseholdRoot household);

    void Add(HouseholdMember member);

    void Record(Guid householdId, string kind, Guid? subject, Guid? actor, DateTimeOffset at);

    /// <summary>
    /// Whether the account has been erased. Asked last in every transaction that adds something of its, so an erasure
    /// running beside it either sees the row and deletes it or is seen here.
    /// </summary>
    Task<bool> IsErasedAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class HouseholdRepository(HouseholdDbContext context) : IHouseholdRepository
{
    public async Task<HouseholdScope?> FindScopeAsync(string slug, Guid accountId, CancellationToken cancellationToken) =>
        await (
            from household in context.Households.AsNoTracking()
            join member in context.HouseholdMembers.AsNoTracking() on household.Id equals member.HouseholdId
            where household.Slug == slug && member.AccountId == accountId
            select new HouseholdScope(
                household.Id, household.Slug, household.Kind, member.AccountId, member.Id, member.Role, member.DisplayName))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<List<HouseholdSummaryServiceModel>> ListOwnAsync(Guid accountId, CancellationToken cancellationToken) =>
        await (
            from household in context.Households.AsNoTracking()
            join member in context.HouseholdMembers.AsNoTracking() on household.Id equals member.HouseholdId
            where member.AccountId == accountId
            orderby household.Kind == HouseholdKinds.Personal ? 0 : 1, household.Name, household.CreatedAt
            select new HouseholdSummaryServiceModel(
                household.Slug, household.Name, household.Kind, member.Role, household.MemberCount))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<HouseholdRoot?> ReadAsync(Guid householdId, CancellationToken cancellationToken) =>
        context.Households.AsNoTracking().SingleOrDefaultAsync(household => household.Id == householdId, cancellationToken);

    public Task<List<HouseholdMember>> MembersAsync(Guid householdId, CancellationToken cancellationToken) =>
        context.HouseholdMembers.AsNoTracking()
            .Where(member => member.HouseholdId == householdId)
            .OrderBy(member => member.Role == HouseholdRoles.Owner ? 0 : 1)
            .ThenBy(member => member.JoinedAt)
            .ThenBy(member => member.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryTakePlaceAsync(Guid householdId, int maxMembers, CancellationToken cancellationToken) =>
        await context.Households
            .Where(household => household.Id == householdId && household.MemberCount < maxMembers)
            .ExecuteUpdateAsync(
                set => set.SetProperty(household => household.MemberCount, household => household.MemberCount + 1),
                cancellationToken).ConfigureAwait(false) == 1;

    public async Task<bool> GiveUpPlaceAsync(Guid householdId, CancellationToken cancellationToken) =>
        await context.Households
            .Where(household => household.Id == householdId)
            .ExecuteUpdateAsync(
                set => set.SetProperty(household => household.MemberCount, household => household.MemberCount - 1),
                cancellationToken).ConfigureAwait(false) == 1;

    public async Task<bool> LockAsync(Guid householdId, CancellationToken cancellationToken) =>
        await context.Households
            .Where(household => household.Id == householdId)
            .ExecuteUpdateAsync(
                set => set.SetProperty(household => household.MemberCount, household => household.MemberCount),
                cancellationToken).ConfigureAwait(false) == 1;

    public async Task<bool> ChangeRoleAsync(Guid memberId, string from, string to, CancellationToken cancellationToken) =>
        await context.HouseholdMembers
            .Where(member => member.Id == memberId && member.Role == from)
            .ExecuteUpdateAsync(set => set.SetProperty(member => member.Role, to), cancellationToken)
            .ConfigureAwait(false) == 1;

    public async Task<Guid?> RemoveMemberAsync(Guid memberId, CancellationToken cancellationToken)
    {
        var account = await context.HouseholdMembers.AsNoTracking()
            .Where(member => member.Id == memberId && member.Role == HouseholdRoles.Member)
            .Select(member => (Guid?)member.AccountId)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return account is not null
            && await context.HouseholdMembers
                .Where(member => member.Id == memberId && member.Role == HouseholdRoles.Member)
                .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) == 1
            ? account
            : null;
    }

    public async Task<bool> DeleteIfAloneAsync(Guid householdId, CancellationToken cancellationToken) =>
        await context.Households
            .Where(household => household.Id == householdId && household.MemberCount == 1)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) == 1;

    public async Task<bool> RenameAsync(Guid householdId, int version, string name, CancellationToken cancellationToken) =>
        await context.Households
            .Where(household => household.Id == householdId && household.Version == version)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(household => household.Name, name)
                    .SetProperty(household => household.Version, household => household.Version + 1),
                cancellationToken).ConfigureAwait(false) == 1;

    public async Task<bool> RenameMemberAsync(Guid memberId, string name, CancellationToken cancellationToken) =>
        await context.HouseholdMembers
            .Where(member => member.Id == memberId)
            .ExecuteUpdateAsync(set => set.SetProperty(member => member.DisplayName, name), cancellationToken)
            .ConfigureAwait(false) == 1;

    public void Add(HouseholdRoot household) => context.Households.Add(household);

    public void Add(HouseholdMember member) => context.HouseholdMembers.Add(member);

    public void Record(Guid householdId, string kind, Guid? subject, Guid? actor, DateTimeOffset at) =>
        context.HouseholdActivity.Add(new HouseholdActivity
        {
            Id = Guid.CreateVersion7(at),
            HouseholdId = householdId,
            Kind = kind,
            SubjectAccountId = subject,
            ActorAccountId = actor,
            At = at,
        });

    /// <remarks>
    /// An update that changes nothing, rather than a read. With read-committed snapshot on, which is Azure SQL's default,
    /// a read does not wait for an erasure that is still running and answers as if there were none; an update waits.
    /// </remarks>
    public async Task<bool> IsErasedAsync(Guid accountId, CancellationToken cancellationToken) =>
        await context.HouseholdAccountErasures
            .Where(row => row.AccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ErasedAt, row => row.ErasedAt), cancellationToken)
            .ConfigureAwait(false) > 0;
}
