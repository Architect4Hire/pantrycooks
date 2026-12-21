namespace PantryCooks.BuildingBlocks.Persistence;

/// <summary>
/// An account-owned row (<c>.claude/rules/tenancy.md</c>, "Data zones"): one account's own data, which only that
/// account reads or changes. Its <see cref="AccountId"/> is required and indexed, set by the server from the session
/// at creation and never from a request, and the service's context gives the entity a global query filter on it.
/// </summary>
public interface IAccountOwned
{
    Guid AccountId { get; }
}

/// <summary>
/// A household-owned row (<c>.claude/rules/tenancy.md</c>, "Data zones"): shared by the members of one household and
/// by nobody else. Its <see cref="HouseholdId"/> is required and indexed, set by the server from the household the
/// request resolved and never from a request, and the service's context gives the entity a global query filter on it.
/// </summary>
public interface IHouseholdOwned
{
    Guid HouseholdId { get; }
}
