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

/// <summary>One recipe to read, as a week's plan asks for it: at the count and in the system it was planned at.</summary>
internal sealed record RecipeToRead(Guid RecipeId, int? Servings, string? Units);

/// <summary>
/// A recipe's lines as the cook's page showed them, from Recipes (SL-01, RP.5.2): Household's one synchronous hop, made
/// when a cook adds a recipe to a list, and once per planned recipe when a week's plan is built into one (MP-02,
/// RP.5.10) — a fan-out of that same hop, never a chain of them (<c>.claude/rules/services.md</c>, "Communication").
/// Recipes owns the arithmetic that scales and converts a line, so it is asked rather than copied.
/// </summary>
internal interface IRecipeShoppingGateway
{
    Task<RecipeRead> ReadAsync(Guid recipeId, int? servings, string? units, CancellationToken cancellationToken);

    /// <summary>
    /// Several recipes at once, for a week's plan built into a list (MP-02, RP.5.10): the same read, a few at a time,
    /// in the order they were asked for. One recipe that could not be read is one answer that says so, not a failure
    /// of the rest — the build leaves it out and the cook is told which (PC-471).
    /// </summary>
    Task<IReadOnlyList<RecipeRead>> ReadManyAsync(
        IReadOnlyList<RecipeToRead> recipes, CancellationToken cancellationToken);
}

internal sealed class RecipeShoppingGateway(RecipesInternalClient recipes, ILogger<RecipeShoppingGateway> logger)
    : IRecipeShoppingGateway
{
    /// <summary>
    /// How many of a week's recipes are read at once. A few, not all: a dozen requests in flight from one press is a
    /// burst on one service, and the cook waits for the slowest of each batch rather than for all of them in turn.
    /// </summary>
    private const int AtOnce = 4;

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

    public async Task<IReadOnlyList<RecipeRead>> ReadManyAsync(
        IReadOnlyList<RecipeToRead> recipes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recipes);

        var reads = new RecipeRead[recipes.Count];
        for (var from = 0; from < recipes.Count; from += AtOnce)
        {
            var batch = recipes.Skip(from).Take(AtOnce).ToList();
            var answers = await Task.WhenAll(batch.Select(recipe =>
                ReadAsync(recipe.RecipeId, recipe.Servings, recipe.Units, cancellationToken))).ConfigureAwait(false);

            for (var at = 0; at < answers.Length; at++)
            {
                reads[from + at] = answers[at];
            }
        }

        return reads;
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
