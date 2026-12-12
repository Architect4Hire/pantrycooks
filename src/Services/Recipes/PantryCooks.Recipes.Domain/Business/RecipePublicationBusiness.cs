using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// Every published recipe as its <see cref="RecipeVersionPublishedV1"/> would carry it, a page at a time (RP.1.13,
/// PC-179): what a consumer fills an empty copy from. The same mapping the event is written with, so a backfilled copy
/// and an event-fed one cannot differ.
/// </summary>
internal interface IRecipePublicationBusiness
{
    Task<PublishedRecipesPageV1> ListAsync(Guid? after, CancellationToken cancellationToken);
}

internal sealed class RecipePublicationBusiness(IRecipeDataLayer recipes) : IRecipePublicationBusiness
{
    public async Task<PublishedRecipesPageV1> ListAsync(Guid? after, CancellationToken cancellationToken)
    {
        const int Take = RecipesInternalRoutes.MaxPublishedPage;

        var (page, idsRead, lastIdRead) = await recipes.ListPublishedAsync(after, Take, cancellationToken).ConfigureAwait(false);
        var events = page.Select(row => RecipePublication.ToEvent(row.Recipe, row.Revision)).ToList();

        // A full page of ids may have a next one; the id to ask after is the last one read, even if it left the public
        // between the two reads, so the sweep never ends early or skips. A short page is the last.
        return new PublishedRecipesPageV1(events, idsRead < Take ? null : lastIdRead);
    }
}
