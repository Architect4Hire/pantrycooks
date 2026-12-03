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
}
