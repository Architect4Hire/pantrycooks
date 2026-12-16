using System.Globalization;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Media.Contracts;

namespace PantryCooks.Community.Domain.Managers.MadeIts;

/// <summary>
/// What an account sends to check in (<c>PUT /api/v1/me/made-its/{recipeId}</c>, CM-04, RP.3.8).
/// </summary>
/// <remarks>
/// A replace, and there is no create: one check-in per account per recipe per day means the replace <b>is</b> the
/// operation for today's, so sending it twice leaves the same state and a lost answer costs nothing
/// (<c>.claude/rules/api-contract.md</c>, "Resource conventions"). There is no field for the day: a check-in is for
/// today, by the server's clock, and a cook who made it last week says so in the note.
/// </remarks>
/// <param name="Note">
/// How it went, or null for a bare check-in. A note goes to a moderator before anyone else reads it; clearing it
/// takes the published one down with the author's own hand, which needs no decision.
/// </param>
/// <param name="PhotoAssetIds">
/// Media asset ids, in the order they should be shown, or null for none. Every one must be a picture this account
/// uploaded for a review and that Media has finished (PC-310's rule).
/// </param>
public sealed record WriteMadeItViewModel(string? Note, IReadOnlyList<Guid>? PhotoAssetIds);

/// <summary>
/// A recipe's made-it figures as every reader gets them (CM-04, RP.3.8).
/// </summary>
/// <remarks>
/// <see cref="GalleryCount"/> is never larger than <see cref="MadeItCount"/> and is usually smaller: a check-in
/// counts at once and its note and photographs wait for a person (PC-336), so a recipe may honestly read "12 cooks
/// have made this" with three check-ins in the gallery. The page says both figures rather than letting one stand
/// for the other.
/// </remarks>
/// <param name="MadeItCount">How many times cooks have said they made it.</param>
/// <param name="GalleryCount">How many of those have a note or photographs a moderator has published.</param>
public sealed record MadeItFiguresServiceModel(int MadeItCount, int GalleryCount);

/// <summary>One rendition of a check-in's photograph, as the gallery draws it.</summary>
/// <param name="Id">Media's rendition id.</param>
/// <param name="Url">Where its bytes are, built from Media's own route.</param>
/// <param name="Width">Its width in pixels: the <c>srcset</c> width descriptor.</param>
/// <param name="Height">Its height, so a page reserves the space before the bytes arrive (NF-06).</param>
/// <param name="ByteSize">How large it is.</param>
public sealed record MadeItRenditionServiceModel(Guid Id, string Url, int Width, int Height, long ByteSize);

/// <summary>
/// Every rendition of one format, with the <c>srcset</c> attribute value a page writes verbatim. The browser does
/// no arithmetic on it and builds no URL of its own (<c>.claude/rules/frontend.md</c>).
/// </summary>
/// <param name="Format">One of <c>avif</c>, <c>webp</c>, <c>jpeg</c>.</param>
/// <param name="MediaType">The <c>type</c> of the <c>&lt;source&gt;</c> it belongs in.</param>
/// <param name="Srcset">The attribute value: each URL and its width descriptor, narrowest first.</param>
/// <param name="Renditions">The renditions themselves, narrowest first.</param>
public sealed record MadeItSourceServiceModel(
    string Format, string MediaType, string Srcset, IReadOnlyList<MadeItRenditionServiceModel> Renditions);

/// <summary>
/// One photograph on a check-in, as a page draws it (CM-04, RP.3.8): the intrinsic size, the uploader's own words
/// about what is visible, the credit they are owed, and a source per format.
/// </summary>
/// <remarks>
/// The alt text is the uploader's description and nothing else — never the recipe's title, which says nothing about
/// the pixels (<c>.claude/rules/media.md</c>).
/// </remarks>
/// <param name="AssetId">Media's asset id, which is what a page keys its list on.</param>
/// <param name="Width">The oriented original's width.</param>
/// <param name="Height">The oriented original's height.</param>
/// <param name="AltText">What is visible in it, in the uploader's own words, or null.</param>
/// <param name="RightsHolder">Who holds the copyright, or null.</param>
/// <param name="Attribution">The credit line to show beside it, or null.</param>
/// <param name="Sources">One source per format, widest browser support last.</param>
public sealed record MadeItPictureServiceModel(
    Guid AssetId,
    int Width,
    int Height,
    string? AltText,
    string? RightsHolder,
    string? Attribution,
    IReadOnlyList<MadeItSourceServiceModel> Sources);

/// <summary>
/// One published check-in as the public reads it (CM-04, RP.3.8).
/// </summary>
/// <remarks>
/// <b>A name only where its owner published one</b> (CM-08, RP.3.9, which closes PC-329). <see cref="Author"/> is the
/// author's public profile, and it is null wherever there is none, which is what every card answered before profiles
/// existed. The author key stays in the row for the erasure to find it by and is still not a public fact.
/// </remarks>
/// <param name="Id">Community's id for the check-in, which is what a page keys its list on.</param>
/// <param name="MadeOn">The day it was made, in UTC.</param>
/// <param name="Note">The note a moderator published, or null for a check-in that shows photographs alone.</param>
/// <param name="PublishedAt">When the content reached the gallery.</param>
/// <param name="Photos">Its photographs, in the author's own order.</param>
/// <param name="Author">Who made it, where they have a public profile; null otherwise.</param>
public sealed record MadeItServiceModel(
    Guid Id,
    DateOnly MadeOn,
    string? Note,
    DateTimeOffset PublishedAt,
    IReadOnlyList<MadeItPictureServiceModel> Photos,
    Profiles.ProfileBylineServiceModel? Author);

/// <summary>
/// One recipe's made-it figures and a page of its gallery (<c>GET /api/v1/made-its?recipe=</c>, CM-04, RP.3.8).
/// </summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Figures">Its figures.</param>
/// <param name="MadeIts">This page of published check-ins, most recently published first.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record RecipeMadeItsServiceModel(
    Guid RecipeId,
    MadeItFiguresServiceModel Figures,
    IReadOnlyList<MadeItServiceModel> MadeIts,
    string? NextCursor);

/// <summary>
/// The signed-in account's own check-in of one recipe (<c>GET</c>/<c>PUT /api/v1/me/made-its/{recipeId}</c>, CM-04,
/// RP.3.8): today's, how many times they have made it, where its content is and why.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Id"/> is null when this account has not checked in <em>today</em>, which is the panel's "I made this"
/// and not an error: a read of your own check-in is a question with an answer either way.
/// <see cref="TimesMade"/> still counts every earlier day.
/// </para>
/// <para>
/// <see cref="Reason"/> is the moderator's own words. Community holds both the check-in and the decision, so this is
/// one read rather than two (PC-305's split was between two services).
/// </para>
/// </remarks>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Id">Today's check-in, or null when there is none.</param>
/// <param name="MadeOn">The day today's check-in is for, or null.</param>
/// <param name="Note">The note as this account last wrote it, or null.</param>
/// <param name="PublishedNote">The note the gallery shows now, or null — which may be an earlier reading of it.</param>
/// <param name="Photos">Its photographs as this account last named them, drawn so the panel shows them.</param>
/// <param name="ContentState">One of <c>MadeItContentStates</c>: where the note and the photographs are.</param>
/// <param name="Reason">Why, in the moderator's words, for a refusal or a request for changes; null otherwise.</param>
/// <param name="UpdatedAt">When today's check-in last changed, or null when there is none.</param>
/// <param name="TimesMade">How many days this account has said it made this recipe, today included.</param>
/// <param name="Figures">The recipe's figures, so the panel shows the count without a second read.</param>
public sealed record MyMadeItServiceModel(
    Guid RecipeId,
    Guid? Id,
    DateOnly? MadeOn,
    string? Note,
    string? PublishedNote,
    IReadOnlyList<MadeItPictureServiceModel> Photos,
    string ContentState,
    string? Reason,
    DateTimeOffset? UpdatedAt,
    int TimesMade,
    MadeItFiguresServiceModel Figures);

/// <summary>What the check-ins' own module decides about a deployment (CM-04, RP.3.8).</summary>
public sealed class CommunityMadeItOptions
{
    public const string SectionName = "Community:MadeIts";

    /// <summary>
    /// How many check-ins <b>with something to show</b> one account may send for moderation in a rolling day.
    /// </summary>
    /// <remarks>
    /// <para>
    /// "One per account per recipe per day" is the restriction and the unique index holds it, but it bounds one
    /// recipe: without this an account could check in on two hundred recipes in an afternoon, each with four
    /// photographs, and the queue would be that and nothing else. A bare check-in is not counted — there is nothing in
    /// it for a moderator (PC-336) — and the gateway's <c>account</c> policy bounds those at the edge.
    /// </para>
    /// <para>
    /// Counted from the account's own queue rows rather than a counter in memory a restart forgets, as a
    /// submission's allowance is (PC-307) and a review's is (RP.3.7).
    /// </para>
    /// <para>
    /// <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded
    /// (<c>.claude/rules/backend.md</c>, "Limits"); this is the allowance that prompt will take over.
    /// </para>
    /// </remarks>
    public int MaxCheckInsADay { get; set; } = 20;
}

/// <summary>How many check-ins one page of the gallery holds.</summary>
internal static class MadeItPaging
{
    public const int DefaultPageSize = 12;

    public const int MaxPageSize = 48;
}

/// <summary>
/// Where a page of the gallery ended, opaque to the caller: the instant and the id it ended on, in ticks, as the
/// reviews' own cursor is written (<c>ReviewCursor</c>).
/// </summary>
internal static class MadeItCursor
{
    public static string Write(DateTimeOffset publishedAt, Guid id) =>
        string.Create(CultureInfo.InvariantCulture, $"{publishedAt.UtcTicks}.{id:N}");

    public static (DateTimeOffset PublishedAt, Guid Id)? Read(string cursor)
    {
        var parts = cursor.Split('.');

        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : null;
    }
}

/// <summary>
/// What a queue row says a check-in is about (CM-04, RP.3.8).
/// </summary>
/// <remarks>
/// A check-in has no title of its own. Its note's opening stands in for one, as a review's words do (PC-328); a
/// check-in that shows photographs alone says so, naming the recipe, so a moderator reading the queue knows what the
/// row is before they open it. The whole of the note and every photograph are read from Community's own store by the
/// moderators' detail read (PC-259's rule: Community reads its own content and calls nobody).
/// </remarks>
internal static partial class ModerationMadeItTitles
{
    /// <summary>
    /// What the queue's row shows for a check-in: the note's opening, or what it is a photograph of.
    /// </summary>
    public static string For(string? note, int photoCount, string? recipeTitle)
    {
        var folded = Whitespace().Replace(note ?? string.Empty, " ").Trim();

        if (folded.Length > 0)
        {
            return folded.Length <= ModerationLengths.Title ? folded : folded[..ModerationLengths.Title];
        }

        // No note at all: the row says what the pictures are of, so the queue is readable. The recipe's title is
        // Community's own copy of a published title every visitor already reads (PC-327), not a call to Recipes.
        var of = string.IsNullOrWhiteSpace(recipeTitle) ? "a recipe" : recipeTitle.Trim();
        var said = photoCount == 1
            ? string.Create(CultureInfo.InvariantCulture, $"A photograph of {of}")
            : string.Create(CultureInfo.InvariantCulture, $"{photoCount} photographs of {of}");

        return said.Length <= ModerationLengths.Title ? said : said[..ModerationLengths.Title];
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\s+")]
    private static partial System.Text.RegularExpressions.Regex Whitespace();
}

/// <summary>How a check-in's rows become what a reader reads (CM-04, RP.3.8).</summary>
internal static class MadeItMapping
{
    /// <summary>The order a <c>&lt;picture&gt;</c>'s sources are written in: best first, widest support last.</summary>
    private static readonly string[] FormatOrder = ["avif", "webp", "jpeg"];

    /// <summary>One recipe's made-it figures as every reader gets them.</summary>
    public static MadeItFiguresServiceModel Figures(RecipeRatingSummary? summary) => summary is null
        ? new MadeItFiguresServiceModel(0, 0)
        : new MadeItFiguresServiceModel(summary.MadeItCount, summary.MadeItGalleryCount);

    /// <summary>
    /// One published check-in for the gallery. Only ever called for a row whose content has been published.
    /// </summary>
    public static MadeItServiceModel ToPublicModel(
        RecipeMadeIt madeIt,
        IReadOnlyDictionary<Guid, CommunityPictureRecord> pictures,
        IReadOnlyDictionary<Guid, Profiles.CommunityProfile> bylines)
    {
        ArgumentNullException.ThrowIfNull(madeIt);
        ArgumentNullException.ThrowIfNull(bylines);

        return new MadeItServiceModel(
            madeIt.Id,
            madeIt.MadeOn,

            // The note a moderator passed, which may be an earlier reading than the author's latest: an edit raises
            // ContentVersion and leaves this alone (RC-11's rule, PC-325), so a note being rewritten stays on the
            // page as it was passed rather than emptying the card.
            madeIt.PublishedNote,
            madeIt.PublishedAt ?? madeIt.UpdatedAt,
            Pictures(PublishedPhotos(madeIt), pictures),

            // Whose it is, where its author published a profile; null for an author who has not (PC-329's rule, kept
            // by the prompt that closed it).
            Profiles.ProfileMapping.Byline(
                madeIt.AuthorAccountId is { } author && bylines.TryGetValue(author, out var profile)
                    ? profile
                    : null));
    }

    /// <summary>The account's own check-in for today, or the empty answer when it has none.</summary>
    public static MyMadeItServiceModel ToMyModel(
        Guid recipeId,
        RecipeMadeIt? madeIt,
        int timesMade,
        RecipeRatingSummary? summary,
        IReadOnlyDictionary<Guid, CommunityPictureRecord> pictures) => new(
        recipeId,
        madeIt?.Id,
        madeIt?.MadeOn,
        madeIt?.Note,
        madeIt?.PublishedNote,
        madeIt is null
            ? []
            : Pictures([.. madeIt.Photos.OrderBy(photo => photo.Position).Select(photo => photo.AssetId)], pictures),
        madeIt?.ContentState ?? MadeItContentStates.None,
        madeIt?.ContentReason,
        madeIt?.UpdatedAt,
        timesMade,
        Figures(summary));

    /// <summary>
    /// The asset ids of the photographs the gallery may draw: those passed in the reading now published.
    /// </summary>
    /// <remarks>
    /// A photograph added by an edit carries no published reading yet, so it is not in the gallery while it waits;
    /// one that was passed and has since been removed from the check-in has no row at all.
    /// </remarks>
    public static IReadOnlyList<Guid> PublishedPhotos(RecipeMadeIt madeIt)
    {
        ArgumentNullException.ThrowIfNull(madeIt);

        return
        [
            .. madeIt.Photos
                .Where(photo => photo.PublishedContentVersion != null
                    && photo.PublishedContentVersion == madeIt.PublishedContentVersion)
                .OrderBy(photo => photo.Position)
                .Select(photo => photo.AssetId),
        ];
    }

    /// <summary>
    /// The named pictures as a page draws them, in the order named. One the projection has not caught up with is
    /// left out rather than half-drawn: the gallery shows the rest, and the next read has it
    /// (<c>.claude/rules/services.md</c>, "Consistency").
    /// </summary>
    public static IReadOnlyList<MadeItPictureServiceModel> Pictures(
        IReadOnlyList<Guid> assetIds, IReadOnlyDictionary<Guid, CommunityPictureRecord> pictures)
    {
        ArgumentNullException.ThrowIfNull(assetIds);
        ArgumentNullException.ThrowIfNull(pictures);

        var drawn = new List<MadeItPictureServiceModel>(assetIds.Count);

        foreach (var assetId in assetIds)
        {
            if (pictures.TryGetValue(assetId, out var picture))
            {
                drawn.Add(ToPicture(picture));
            }
        }

        return drawn;
    }

    private static MadeItPictureServiceModel ToPicture(CommunityPictureRecord picture) => new(
        picture.AssetId,
        picture.Width,
        picture.Height,
        picture.AltText,
        picture.RightsHolder,
        picture.Attribution,
        Sources(picture.Renditions));

    /// <summary>
    /// One source per format, in <see cref="FormatOrder"/>. A format with no renditions is left out rather than
    /// offered empty, and a format Media adds later that this list does not rank goes last, in its own source,
    /// rather than being dropped (RP.1.2's own mapping, which this follows).
    /// </summary>
    private static IReadOnlyList<MadeItSourceServiceModel> Sources(
        IReadOnlyList<CommunityRenditionRecord> renditions)
    {
        var sources = new List<MadeItSourceServiceModel>();

        var formats = renditions
            .Select(rendition => rendition.Format)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(format => Array.IndexOf(FormatOrder, format) is var rank && rank >= 0 ? rank : FormatOrder.Length)
            .ThenBy(format => format, StringComparer.Ordinal);

        foreach (var format in formats)
        {
            var ofFormat = renditions
                .Where(rendition => rendition.Format == format)
                .OrderBy(rendition => rendition.Width)
                .Select(rendition => new MadeItRenditionServiceModel(
                    rendition.Id,
                    MediaRoutes.RenditionUrl(rendition.Id),
                    rendition.Width,
                    rendition.Height,
                    rendition.ByteSize))
                .ToList();

            // Each URL with its width descriptor, narrowest first: the attribute value a page writes verbatim.
            var srcset = string.Join(
                ", ",
                ofFormat.Select(rendition =>
                    $"{rendition.Url} {rendition.Width.ToString(CultureInfo.InvariantCulture)}w"));

            sources.Add(new MadeItSourceServiceModel(
                format,
                renditions.First(rendition => rendition.Format == format).MediaType,
                srcset,
                ofFormat));
        }

        return sources;
    }
}
