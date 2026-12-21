using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Household.Contracts;

/// <summary>The Household service's names, as the rest of the platform refers to it.</summary>
public static class HouseholdService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "household";
}

/// <summary>
/// Household has erased everything it held about an account (<c>.claude/rules/tenancy.md</c>, "Ownership across
/// services"). One of the answers Identity waits for before an account's deletion is complete (PC-53).
/// </summary>
/// <remarks>
/// The account's personal household is gone, and so is its place in every shared one with the name it went by there.
/// A shared household stays for the people still in it (PC-411).
/// </remarks>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Household finished erasing it.</param>
[IntegrationEvent("Household.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
