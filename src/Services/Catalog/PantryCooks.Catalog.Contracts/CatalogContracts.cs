using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Catalog.Contracts;

/// <summary>The Catalog service's names, as the rest of the platform refers to it.</summary>
public static class CatalogService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "catalog";
}

/// <summary>
/// Catalog has erased everything it held about an account (<c>.claude/rules/tenancy.md</c>, "Ownership across
/// services"). Identity's answer to its own <c>AccountDeletionRequested</c>, which completes the deletion once every
/// participating service has answered (PC-53).
/// </summary>
/// <remarks>
/// <para>
/// Catalog is platform reference data and held nothing about anyone until RP.3.1, which records who changed an
/// ingredient — the gap RP.0.9 left under PC-62. What is erased is the actor of every recorded action: the actions
/// themselves stay, as an audit does, and lose whom they name (<c>AccountErasure.Anonymize</c>).
/// </para>
/// <para>
/// An account that never edited the catalogue still answers. Identity is owed a reply from every participating
/// service, and "nothing to erase" is a complete answer.
/// </para>
/// </remarks>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Catalog finished erasing it.</param>
[IntegrationEvent("Catalog.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
