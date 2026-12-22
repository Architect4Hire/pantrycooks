using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Household.Domain.Gateways.Recipes;

internal enum RecipeReadStatus
{
    Found,
    NotFound,

    /// <summary>Recipes refused the serving count or the measuring system.</summary>
    Refused,

    /// <summary>Recipes could not be reached, or did not answer in time.</summary>
    Unavailable,
}

internal sealed record RecipeRead(RecipeReadStatus Status, RecipeForList? Recipe = null);

/// <summary>
/// A recipe's lines as the cook's page showed them, from Recipes (SL-01, RP.5.2): Household's one synchronous hop, made
/// when a cook adds a recipe to a list (<c>.claude/rules/services.md</c>, "Communication"). Recipes owns the arithmetic
/// that scales and converts a line, so it is asked rather than copied.
/// </summary>
internal interface IRecipeShoppingGateway
{
    Task<RecipeRead> ReadAsync(Guid recipeId, int? servings, string? units, CancellationToken cancellationToken);
}

internal sealed class RecipeShoppingGateway(RecipesInternalClient recipes, ILogger<RecipeShoppingGateway> logger)
    : IRecipeShoppingGateway
{
    public async Task<RecipeRead> ReadAsync(Guid recipeId, int? servings, string? units, CancellationToken cancellationToken)
    {
        try
        {
            return await recipes.GetShoppingAsync(recipeId, servings, units, cancellationToken).ConfigureAwait(false) is { } recipe
                ? new RecipeRead(RecipeReadStatus.Found, Map(recipe))
                : new RecipeRead(RecipeReadStatus.NotFound);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.BadRequest)
        {
            return new RecipeRead(RecipeReadStatus.Refused);
        }
        // Not reached, too slow, or an answer that is not the contract: whichever, nothing was read and nothing is written.
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException
            && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Recipes did not answer a shopping read: {ExceptionType}.", exception.GetType().Name);
            return new RecipeRead(RecipeReadStatus.Unavailable);
        }
    }

    /// <summary>Recipes' contract into Household's own shape, here and nowhere else.</summary>
    internal static RecipeForList Map(RecipeShoppingV1 recipe) => new(
        recipe.RecipeId,
        recipe.Slug,
        recipe.Title,
        [.. recipe.Lines.Select(line => new RecipeLineForList(
            line.LineId,
            line.Shown,
            line.Amount,
            line.Quantity?.Kind,
            line.Quantity?.Numerator,
            line.Quantity?.Denominator,
            line.Quantity?.HighNumerator,
            line.Quantity?.HighDenominator,
            line.Unit,
            line.IngredientKey,
            line.IngredientName,
            line.Item,
            line.Optional,
            line.PlainCount,
            line.CountWord))]);
}
