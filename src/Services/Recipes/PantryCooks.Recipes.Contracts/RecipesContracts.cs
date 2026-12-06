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
/// It also clears the account as the author of every recipe it wrote (RP.1.7, PC-137). The recipes themselves stay,
/// published or not, and show no byline.
/// </para>
/// </remarks>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Recipes finished erasing it.</param>
[IntegrationEvent("Recipes.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
