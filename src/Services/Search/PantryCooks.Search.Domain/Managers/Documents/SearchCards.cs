using System.Globalization;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Managers.Documents;

/// <summary>
/// A recipe's card as an answer carries it, built from Search's own copy rather than from the engine (RP.1.17).
/// </summary>
/// <remarks>
/// <para>
/// The home feed's rows are read out of Search's tables, so they need the same card the recipe search answers with.
/// It is built through <see cref="SearchDocuments.Build"/> — the very document the engine is given — so a card on
/// the home page and the same card in a search result can never disagree, and the byline, the retired-term rule and
/// the picture's rendition order are all decided in one place.
/// </para>
/// <para>
/// This is also why the home page does not need the engine at all: a row is a read of the copy, which is the store
/// of record, and the engine is disposable (PC-176).
/// </para>
/// </remarks>
internal static class SearchCards
{
    /// <summary>The card for one recipe of Search's copy.</summary>
    public static RecipeSearchResultServiceModel From(DocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var document = SearchDocuments.Build(source);

        return new RecipeSearchResultServiceModel(
            Guid.Parse(document.Id, CultureInfo.InvariantCulture),
            document.Slug,
            document.Title,
            document.Summary,
            document.Byline,
            document.Tested,
            document.TotalMinutes,
            document.Difficulty,
            Picture(document.Picture),

            // The figures the card draws, as the engine's own answer carries them (RP.3.7): null where nobody has
            // rated it, so a page draws no stars rather than five empty ones.
            document.RatingCount > 0 ? (decimal)document.Rating : null,
            document.RatingCount);
    }

    /// <summary>A card's picture as an answer carries it: the index's own shape, mapped once for both readers.</summary>
    public static SearchPictureServiceModel? Picture(IndexedPicture? picture) => picture is null
        ? null
        : new SearchPictureServiceModel(
            picture.AssetId,
            picture.Width,
            picture.Height,
            picture.AltText,
            [.. (picture.Sources ?? []).Select(source => new SearchPictureSourceServiceModel(
                source.Format,
                source.MediaType,
                source.Srcset,
                [.. (source.Renditions ?? []).Select(rendition =>
                    new SearchRenditionServiceModel(rendition.Url, rendition.Width, rendition.Height))]))]);
}
