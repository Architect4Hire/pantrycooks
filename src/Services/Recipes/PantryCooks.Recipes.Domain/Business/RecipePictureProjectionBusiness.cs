using Microsoft.Extensions.Logging;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Pictures;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// Keeping the projection of Media's ready pictures (RP.1.2): what Recipes draws a recipe's photographs from, and
/// what a picture is checked against before a recipe may name it.
/// </summary>
internal interface IRecipePictureProjectionBusiness
{
    /// <summary>
    /// Applies one <c>Media.MediaReady.v1</c>. Idempotent, and an event older than what the projection holds is
    /// ignored (<c>.claude/rules/messaging.md</c>, "Consuming").
    /// </summary>
    /// <returns>Whether the projection kept it.</returns>
    Task<bool> ApplyAsync(MediaReadyV1 picture, DateTimeOffset occurredAt, CancellationToken cancellationToken);
}

internal sealed class RecipePictureProjectionBusiness(
    IRecipeDataLayer recipes, ILogger<RecipePictureProjectionBusiness> logger) : IRecipePictureProjectionBusiness
{
    public async Task<bool> ApplyAsync(
        MediaReadyV1 picture, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);

        // Every purpose is kept, not only recipe photographs. The purpose is what decides whether a recipe may show
        // a picture (RecipeAdminBusiness), and a projection that silently dropped the others would answer
        // "not ready" for a profile picture — which is true but says the wrong thing, and would make Media's event
        // mean something different to each consumer. Reviews' and profiles' photographs are read from here by the
        // prompts that own them.
        if (!MediaPurposes.All.Contains(picture.Purpose, StringComparer.Ordinal))
        {
            // A purpose Media added that this service has not been taught: a consumer ignores what it does not
            // know rather than refusing the message (.claude/rules/messaging.md, "Versioning").
            logger.LogInformation("A picture arrived for an unknown purpose; it is not projected.");
            return false;
        }

        if (picture.Renditions.Count == 0)
        {
            // Media publishes this only when it has written renditions, so none is a producer defect rather than a
            // message to retry. Nothing is projected: a picture with no rendition is one no page could draw.
            logger.LogError("A ready picture arrived with no renditions; it is not projected.");
            return false;
        }

        if (!Guid.TryParse(picture.AccountId, out var owner))
        {
            // An id a producer's outbox wrote is still checked to be one (.claude/rules/messaging.md, "Consuming").
            // Without an owner this projection could never be erased with its account, so it is not written.
            logger.LogError("A ready picture arrived without an account it belongs to; it is not projected.");
            return false;
        }

        // False when the account's pictures have already been erased: this one arrived too late and nothing of it
        // is kept (PC-101).
        return await recipes
            .ProjectPictureAsync(new PictureUpdate(picture, owner, occurredAt), cancellationToken)
            .ConfigureAwait(false);
    }
}
