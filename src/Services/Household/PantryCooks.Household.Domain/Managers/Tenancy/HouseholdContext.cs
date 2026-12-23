namespace PantryCooks.Household.Domain.Managers.Tenancy;

/// <summary>
/// The household a request acts in, and what its caller is there: resolved by the server from the route's slug and the
/// session account's own membership, and from nothing else (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
/// <param name="HouseholdId">The household every household-owned row of the request is filtered to.</param>
/// <param name="Slug">Its address.</param>
/// <param name="Kind">One of <see cref="Households.HouseholdKinds"/>.</param>
/// <param name="AccountId">The caller.</param>
/// <param name="MemberId">The caller's membership, which is how other members refer to them.</param>
/// <param name="Role">One of <see cref="Households.HouseholdRoles"/>.</param>
/// <param name="DisplayName">
/// What the caller chose to be called here (PC-410): what a live notice and a line's "added by" say they did it
/// (RP.5.7). Null in a personal household, where nobody else reads it.
/// </param>
public sealed record HouseholdScope(
    Guid HouseholdId, string Slug, string Kind, Guid AccountId, Guid MemberId, string Role, string? DisplayName = null);

/// <summary>
/// The current request's household, once it has been entered. Before that there is none, and a query finds only what is
/// the caller's own (<see cref="HouseholdDbContext"/>).
/// </summary>
public interface IHouseholdContext
{
    HouseholdScope? Current { get; }
}

/// <summary>
/// Set once per request. A second household in one request would leave rows of the first tracked beside rows of the
/// second, so it is refused rather than switched to.
/// </summary>
internal sealed class HouseholdContext : IHouseholdContext
{
    public HouseholdScope? Current { get; private set; }

    public void Enter(HouseholdScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (Current is { } entered && entered.HouseholdId != scope.HouseholdId)
        {
            throw new InvalidOperationException("A request acts in one household, and this one has already entered another.");
        }

        Current = scope;
    }

    /// <summary>The household entered, for an operation that is only ever reached through a household's route.</summary>
    public HouseholdScope Require() =>
        Current ?? throw new InvalidOperationException("No household has been entered for this request.");
}
