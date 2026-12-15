using PantryCooks.BuildingBlocks.Results;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// The problems every write of a recipe answers with, and the trimming each does first. One place, because an
/// editor's save, a member's submission (RP.3.5) and the content rules they share must say the same thing about the
/// same fault: a title longer than the column is one message, not one per route.
/// </summary>
internal static class RecipeProblems
{
    /// <summary>A value with nothing in it is nothing, not an empty string.</summary>
    public static string? Trimmed(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>A slug as it is stored: trimmed and lower-case.</summary>
    public static string? Normalized(string slug) => Trimmed(slug)?.ToLowerInvariant();

    /// <summary>
    /// Every problem with one part of a request, answered together, each under the path of the field it is about
    /// (Catalog's shape, RP.0.9).
    /// </summary>
    public static OperationError Invalid(IEnumerable<(string Field, string Message)> errors) =>
        new(RecipeErrorCodes.RecipeInvalid,
            "That is not a recipe PantryCooks can keep.",
            errors
                .GroupBy(error => error.Field, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.Message).ToArray(),
                    StringComparer.Ordinal));

    public static OperationError NotFound() =>
        OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such recipe.");

    public static OperationError TooLong(string field, int limit) =>
        OperationError.ForField(
            RecipeErrorCodes.RecipeInvalid,
            $"The {field} is longer than PantryCooks keeps.",
            field,
            $"Use at most {limit} characters.");
}
