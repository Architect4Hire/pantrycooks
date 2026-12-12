using Microsoft.EntityFrameworkCore;
using PantryCooks.Recipes.Domain.Managers.Pictures;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// Media's facts about the pictures a read names, from Recipes' own projection of <c>Media.MediaReady</c> (RP.1.2):
/// the intrinsic size, the uploader's words, the credit and every rendition with its width. One query for as many
/// pictures as the read asked about.
/// </summary>
/// <remarks>
/// Shared by the recipe read and the recipe box (RP.1.19), which draw the same <c>&lt;picture&gt;</c> from the same
/// rows. A picture the projection has not caught up with is absent rather than half-drawn: the page shows the
/// recipe without it, and the next read has it (<c>.claude/rules/services.md</c>, "Consistency").
/// </remarks>
internal static class ProjectedPictures
{
    public static async Task<IReadOnlyDictionary<Guid, PictureRecord>> LoadAsync(
        RecipesDbContext context, IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken)
    {
        if (assetIds.Count == 0)
        {
            return new Dictionary<Guid, PictureRecord>();
        }

        var pictures = await context.RecipePictures.AsNoTracking()
            .Where(picture => assetIds.Contains(picture.AssetId))
            .Select(picture => new PictureRecord(
                picture.AssetId,
                picture.Width,
                picture.Height,
                picture.AltText,
                picture.RightsHolder,
                picture.Attribution,
                context.RecipePictureRenditions.AsNoTracking()
                    .Where(rendition => rendition.AssetId == picture.AssetId)
                    .OrderBy(rendition => rendition.Width)
                    .Select(rendition => new RenditionRecord(
                        rendition.Id, rendition.Format, rendition.MediaType, rendition.Width, rendition.Height, rendition.ByteSize))
                    .ToList()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return pictures.ToDictionary(picture => picture.AssetId);
    }
}
