using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Domain.Managers.Starter;

namespace PantryCooks.Catalog.Domain.Business;

/// <summary>
/// Loads the starter catalogue (RP.0.9) once per version: every entry is held to the same rules as an editor's create,
/// and is added only when no ingredient has its key or any of its words, so an editor's work is never overwritten.
/// </summary>
internal interface IStarterCatalogueBusiness
{
    Task<StarterImportResult> ImportAsync(StarterCatalogue catalogue, CancellationToken cancellationToken);

    /// <summary>
    /// Loads one version of the starter diet review (RP.1.9) onto the starter ingredients no editor has answered for any
    /// diet yet. Each answer is held to the editors' rules, its ingredient's own allergens included; an entry they refuse
    /// is skipped and logged, never written.
    /// </summary>
    Task<StarterImportResult> ImportDietsAsync(StarterDiets review, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the starter measure review (RP.2.2) once per version onto every listed ingredient no editor has answered,
    /// each held to the editors' own rules.
    /// </summary>
    Task<StarterImportResult> ImportMeasuresAsync(StarterMeasures review, CancellationToken cancellationToken);
}

internal sealed class StarterCatalogueBusiness(
    IIngredientDataLayer data, IOptions<CatalogOptions> options, IClock clock, ILogger<StarterCatalogueBusiness> logger) : IStarterCatalogueBusiness
{
    public async Task<StarterImportResult> ImportAsync(StarterCatalogue catalogue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        var now = clock.UtcNow;
        var entries = new List<(Guid, string, IngredientDraft)>();
        var refused = 0;

        foreach (var entry in catalogue.Ingredients)
        {
            var errors = new List<(string Field, string Message)>();
            var draft = IngredientRules.Check(entry.ToInput(), options.Value.SupportedLocales, errors);
            if (!IngredientRules.IsValidKey(entry.Key) || draft is null)
            {
                refused++;
                logger.LogWarning("Starter ingredient {IngredientKey} was refused: {Fields}.",
                    entry.Key, string.Join(", ", errors.Select(error => error.Field).Distinct(StringComparer.Ordinal)));
                continue;
            }

            entries.Add((Guid.CreateVersion7(now), entry.Key, draft));
        }

        var result = await data.ImportStarterAsync(catalogue.Version, entries, now, cancellationToken).ConfigureAwait(false);
        if (result.AlreadyApplied)
        {
            logger.LogInformation("Starter catalogue {Version} is already loaded.", catalogue.Version);
            return result;
        }

        logger.LogInformation("Loaded starter catalogue {Version}: {Added} added, {Skipped} left to editors' entries, {Refused} refused.",
            catalogue.Version, result.Added, result.Skipped, refused);
        return result with { Skipped = result.Skipped + refused };
    }

    public async Task<StarterImportResult> ImportDietsAsync(StarterDiets review, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);

        var records = (await data.FindByKeysAsync([.. review.Ingredients.Select(entry => entry.Key)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(record => record.Key, StringComparer.Ordinal);

        var answers = new List<(Guid Id, int Version, IReadOnlyList<DietAnswerRecord> Diets)>();
        var refused = 0;

        foreach (var entry in review.Ingredients)
        {
            // Gone, merged, or already answered by an editor: theirs stands, and the review says nothing about it.
            if (!records.TryGetValue(entry.Key, out var record) || record.Status == IngredientStatuses.Merged || record.DietAnswers.Count > 0)
            {
                continue;
            }

            var errors = new List<(string Field, string Message)>();
            var input = record.ToInput() with
            {
                Diets = [.. entry.Diets.Select(answer => new DietAnswerViewModel(answer.Diet, answer.Status, review.Source, review.Citation))],
            };

            if (IngredientRules.Check(input, options.Value.SupportedLocales, errors) is not { } draft)
            {
                refused++;
                logger.LogWarning("Starter diet answers for {IngredientKey} were refused: {Fields}.",
                    entry.Key, string.Join(", ", errors.Select(error => error.Field).Distinct(StringComparer.Ordinal)));
                continue;
            }

            answers.Add((record.Id, record.Version, draft.DietAnswers));
        }

        var result = await data.ImportStarterDietsAsync(review.Version, answers, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (result.AlreadyApplied)
        {
            logger.LogInformation("Starter diet review {Version} is already loaded.", review.Version);
            return result;
        }

        logger.LogInformation("Loaded starter diet review {Version}: {Added} answered, {Skipped} left to editors, {Refused} refused.",
            review.Version, result.Added, result.Skipped, refused);
        return result with { Skipped = result.Skipped + refused };
    }

    public async Task<StarterImportResult> ImportMeasuresAsync(StarterMeasures review, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);

        var records = (await data.FindByKeysAsync([.. review.Ingredients.Select(entry => entry.Key)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(record => record.Key, StringComparer.Ordinal);

        var answers = new List<(Guid Id, int Version, string Measure)>();
        var refused = 0;

        foreach (var entry in review.Ingredients)
        {
            // Gone, merged, or already answered by an editor: theirs stands, and the review says nothing about it.
            if (!records.TryGetValue(entry.Key, out var record) || record.Status == IngredientStatuses.Merged || record.Measure is not null)
            {
                continue;
            }

            var errors = new List<(string Field, string Message)>();
            if (IngredientRules.Check(record.ToInput() with { Measure = entry.Measure }, options.Value.SupportedLocales, errors) is not { } draft
                || draft.Measure is null)
            {
                refused++;
                logger.LogWarning("The starter measure answer for {IngredientKey} was refused: {Fields}.",
                    entry.Key, string.Join(", ", errors.Select(error => error.Field).Distinct(StringComparer.Ordinal)));
                continue;
            }

            answers.Add((record.Id, record.Version, draft.Measure));
        }

        var result = await data.ImportStarterMeasuresAsync(review.Version, answers, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (result.AlreadyApplied)
        {
            logger.LogInformation("Starter measure review {Version} is already loaded.", review.Version);
            return result;
        }

        logger.LogInformation("Loaded starter measure review {Version}: {Added} answered, {Skipped} left to editors, {Refused} refused.",
            review.Version, result.Added, result.Skipped, refused);
        return result with { Skipped = result.Skipped + refused };
    }
}
