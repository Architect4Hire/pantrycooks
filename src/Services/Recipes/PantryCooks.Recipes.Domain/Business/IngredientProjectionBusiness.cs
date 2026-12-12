using Microsoft.Extensions.Logging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Ingredients;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// Keeping the projection of Catalog's canonical ingredients (RP.1.8, PC-141): what the ingredient line parser matches
/// against. Two ways in, one rule — an ingredient is applied when its version is newer than what the projection holds.
/// </summary>
internal interface IIngredientProjectionBusiness
{
    /// <summary>Applies one <c>Catalog.IngredientChanged.v1</c>. Idempotent; an older version is ignored.</summary>
    Task<(IngredientApplication Outcome, string? Problem)> ApplyAsync(IngredientChangedV1 ingredient, CancellationToken cancellationToken);

    /// <summary>
    /// Reads every ingredient from Catalog, page by page, and applies each by the same rule, so a message the broker
    /// lost — or an ingredient that existed before this service subscribed — is made good. Throws when Catalog
    /// cannot be reached; the caller retries.
    /// </summary>
    /// <returns>How many ingredients were newer than what the projection held.</returns>
    Task<int> BackfillAsync(CancellationToken cancellationToken);
}

internal sealed class IngredientProjectionBusiness(
    IIngredientProjectionDataLayer ingredients, ILogger<IngredientProjectionBusiness> logger) : IIngredientProjectionBusiness
{
    /// <summary>More pages than any catalogue will have: a loop that never ends is a Catalog defect, reported.</summary>
    private const int MaxPages = 10_000;

    public async Task<(IngredientApplication Outcome, string? Problem)> ApplyAsync(
        IngredientChangedV1 ingredient, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ingredient);

        var update = WithUsableFacts(IngredientUpdates.From(ingredient));

        if (Problem(update) is { } problem)
        {
            logger.LogError("An ingredient arrived that cannot be projected ({Problem}).", problem);
            return (IngredientApplication.Unprojectable, problem);
        }

        return await ingredients.ApplyAsync(update, cancellationToken).ConfigureAwait(false)
            ? (IngredientApplication.Applied, null)
            : (IngredientApplication.AlreadyCurrent, null);
    }

    public async Task<int> BackfillAsync(CancellationToken cancellationToken)
    {
        var applied = 0;
        string? after = null;

        for (var page = 0; page < MaxPages; page++)
        {
            var (found, next) = await ingredients.ReadCatalogPageAsync(after, cancellationToken).ConfigureAwait(false);
            var valid = new List<IngredientUpdate>(found.Count);

            foreach (var update in found.Select(WithUsableFacts))
            {
                if (Problem(update) is { } problem)
                {
                    logger.LogError("Catalog listed an ingredient that cannot be projected ({Problem}); it is skipped.", problem);
                    continue;
                }

                valid.Add(update);
            }

            applied += await ingredients.ApplyPageAsync(valid, cancellationToken).ConfigureAwait(false);

            // A page that does not move the cursor on would be read forever.
            if (next is null || string.Equals(next, after, StringComparison.Ordinal))
            {
                return applied;
            }

            after = next;
        }

        logger.LogError("Catalog's ingredient read did not end after {Pages} pages; the backfill stopped there.", MaxPages);
        return applied;
    }

    /// <summary>
    /// The update with every allergen and diet answer that cannot be kept dropped — a key or a status missing or too
    /// long for its column, or a key given twice — so that one bad answer reads as nothing known about that tag, which
    /// is not confirmed (RP.1.9). It never makes the whole ingredient unprojectable: that would leave an older version's
    /// answers in force, which may say "free of" what the newer one does not.
    /// </summary>
    internal IngredientUpdate WithUsableFacts(IngredientUpdate update)
    {
        static IReadOnlyList<(string Key, string Status)>? Usable(IReadOnlyList<(string Key, string Status)>? given) =>
            given is null
                ? null
                : [.. given
                    .Where(fact => !string.IsNullOrWhiteSpace(fact.Key) && fact.Key.Length <= IngredientProjectionLengths.FactKey
                        && !string.IsNullOrWhiteSpace(fact.Status) && fact.Status.Length <= IngredientProjectionLengths.State)
                    .GroupBy(fact => fact.Key, StringComparer.Ordinal)
                    .Where(group => group.Count() == 1)
                    .Select(group => group.Single())];

        var allergens = Usable(update.Allergens);
        var diets = Usable(update.Diets);

        if ((allergens?.Count ?? 0) != (update.Allergens?.Count ?? 0) || (diets?.Count ?? 0) != (update.Diets?.Count ?? 0))
        {
            logger.LogWarning("An ingredient arrived with allergen or diet answers that cannot be kept; they are read as not confirmed.");
        }

        return update with { Allergens = allergens, Diets = diets, Measures = UsableMeasures(update.Measures) };
    }

    /// <summary>
    /// The measures with any part that cannot be used dropped (RP.2.2): an answer this service does not know, or a
    /// density that is not a positive weight for a positive amount of a volume unit it can convert. A dropped density
    /// reads as none — "no weight known" — and a dropped answer as unanswered, never as a guess.
    /// </summary>
    internal IngredientMeasuresUpdate? UsableMeasures(IngredientMeasuresUpdate? given)
    {
        if (given is null)
        {
            return null;
        }

        var measure = given.Measure is { } answer && IngredientMeasures.All.Contains(answer, StringComparer.Ordinal) ? answer : null;
        var density = given is { DensityGrams: > 0, DensityAmount: > 0, DensityUnit: { } unit } && Volumes.Contains(unit, StringComparer.Ordinal);

        if ((given.Measure is not null && measure is null) || (given.DensityUnit is not null && !density))
        {
            logger.LogWarning("An ingredient arrived with a measure or a density that cannot be used; it is read as unknown.");
        }

        return density
            ? given with { Measure = measure }
            : new IngredientMeasuresUpdate(null, null, null, measure);
    }

    /// <summary>The volume units a density may be given in: Catalog's.</summary>
    private static readonly string[] Volumes = ["ml", "l", "tsp", "tbsp", "fl-oz", "cup", "pint", "quart", "gallon"];

    /// <summary>
    /// What makes an ingredient impossible to project, or null: an id, a key, a state and a positive version within
    /// the columns that hold them; names and words that fit theirs, each given once. A state this service has not
    /// been taught is not a problem: it is kept, and matches nothing.
    /// </summary>
    internal static string? Problem(IngredientUpdate ingredient)
    {
        if (ingredient.Id == Guid.Empty)
        {
            return "no ingredient id";
        }

        if (string.IsNullOrWhiteSpace(ingredient.Key) || ingredient.Key.Length > IngredientProjectionLengths.Key
            || string.IsNullOrWhiteSpace(ingredient.State) || ingredient.State.Length > IngredientProjectionLengths.State)
        {
            return "a key or state that is missing or too long";
        }

        if (ingredient.Version < 1)
        {
            return "no version";
        }

        if (ingredient.Names.Any(name => string.IsNullOrWhiteSpace(name.Locale) || name.Locale.Length > IngredientProjectionLengths.Locale
                || string.IsNullOrWhiteSpace(name.Singular) || name.Singular.Length > IngredientProjectionLengths.Word
                || name.Plural is { Length: > IngredientProjectionLengths.Word })
            || ingredient.Names.Select(name => name.Locale).Distinct(StringComparer.Ordinal).Count() != ingredient.Names.Count)
        {
            return "a name that is missing, too long or given twice";
        }

        if (ingredient.Words.Any(word => string.IsNullOrWhiteSpace(word.Locale) || word.Locale.Length > IngredientProjectionLengths.Locale
                || string.IsNullOrWhiteSpace(word.Form) || word.Form.Length > IngredientProjectionLengths.Word
                || string.IsNullOrWhiteSpace(word.Kind) || word.Kind.Length > IngredientProjectionLengths.Kind)
            || ingredient.Words.Select(word => (word.Locale, word.Form)).Distinct().Count() != ingredient.Words.Count)
        {
            return "a word that is missing, too long or given twice";
        }

        return null;
    }
}
