using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Recipes.Contracts;

/// <summary>The Recipes service's names, as the rest of the platform refers to it.</summary>
public static class RecipesService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "recipes";
}

/// <summary>
/// Recipes has erased everything it held about an account (<c>.claude/rules/tenancy.md</c>, "Ownership across
/// services"). Identity's answer to its own <c>AccountDeletionRequested</c>, which completes the deletion once every
/// participating service has answered (PC-53).
/// </summary>
/// <remarks>
/// <para>
/// What Recipes holds about an account is its projection of the pictures that account uploaded: their size, the
/// words the uploader wrote about them and the credit they asked for (RP.1.2, PC-101). Erasing it also takes those
/// pictures off the recipes that showed them, because Media has deleted the bytes.
/// </para>
/// <para>
/// A recipe itself is not erased. Published content stays published; its author arrives in RP.1.7 and that prompt
/// decides what a deletion does to a recipe's byline.
/// </para>
/// </remarks>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Recipes finished erasing it.</param>
[IntegrationEvent("Recipes.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
