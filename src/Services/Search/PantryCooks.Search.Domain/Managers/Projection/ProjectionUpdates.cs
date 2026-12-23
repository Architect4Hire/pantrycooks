using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Search.Domain.Managers.Projection;

/// <summary>What applying a message to Search's copy did.</summary>
public enum ProjectionOutcome
{
    /// <summary>The copy changed, and the index work it needs was written to the outbox with it.</summary>
    Applied,

    /// <summary>The copy already held this revision or a newer one; nothing was written.</summary>
    AlreadyCurrent,

    /// <summary>The message cannot be applied by any retry: a producer defect, dead-lettered with its reason.</summary>
    Unprojectable,
}

/// <summary>A recipe's copy as a message or the backfill gives it, checked before it is written.</summary>
internal sealed record RecipeUpdate(
    Guid RecipeId,
    long Revision,
    string Slug,
    string Title,
    string? Summary,
    string Source,
    IReadOnlyList<DocumentLine> Lines,
    IReadOnlyList<Guid> TermIds,
    int? TotalMinutes,
    string? Difficulty,
    bool Tested,
    DocumentPicture? Picture,
    DateTimeOffset PublishedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DocumentTag> DietTags,
    IReadOnlyList<DocumentTag> AllergenTags)
{
    /// <summary>Recipes' public sources: anything else is never indexed, whatever a message says (RC-10, PC-136).</summary>
    public static IReadOnlyList<string> PublicSources { get; } = ["editorial", "community", "pantrypress", "creatorpantry"];

    public static RecipeUpdate From(RecipeVersionPublishedV1 message) => new(
        message.RecipeId,
        message.Revision,
        message.Slug ?? string.Empty,
        message.Title ?? string.Empty,
        message.Summary,
        message.Source ?? string.Empty,
        [.. (message.IngredientLines ?? []).Where(line => line is not null).Select(line => new DocumentLine(line.Text ?? string.Empty, line.IngredientId))],
        [.. (message.TaxonomyTermIds ?? []).Distinct()],
        message.TotalMinutes,
        message.Difficulty,
        message.Tested,
        message.HeroPicture is { } picture
            ? new DocumentPicture(
                picture.AssetId,
                picture.Width,
                picture.Height,
                picture.AltText,
                [.. (picture.Renditions ?? []).Where(rendition => rendition is not null)
                    .Select(rendition => new DocumentRendition(rendition.Id, rendition.Format ?? string.Empty, rendition.MediaType ?? string.Empty, rendition.Width, rendition.Height))])
            : null,
        message.PublishedAt,
        message.UpdatedAt,
        Tags(message.DietTags),
        Tags(message.AllergenTags));

    /// <summary>
    /// The tags a message carries, or none from a producer that predates them (RP.1.16, PC-196). None is nothing
    /// known: a recipe with no tags matches no diet and is free of no allergen, which is the safe answer and the same
    /// one an unanswered tag gives. A key or a state too long for its column is dropped for the same reason.
    /// </summary>
    private static IReadOnlyList<DocumentTag> Tags(IReadOnlyList<PublishedRecipeTagV1>? tags) =>
        [.. (tags ?? [])
            .Where(tag => tag is not null
                && !string.IsNullOrWhiteSpace(tag.Key) && tag.Key.Length <= ProjectionLengths.Key
                && !string.IsNullOrWhiteSpace(tag.State) && tag.State.Length <= ProjectionLengths.Code)
            .GroupBy(tag => tag.Key, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => new DocumentTag(group.Key, group.Single().State))];

    /// <summary>Why it cannot be written, or null when it can.</summary>
    public string? Problem()
    {
        if (RecipeId == Guid.Empty)
        {
            return "no recipe id";
        }

        if (!PublicSources.Contains(Source, StringComparer.Ordinal))
        {
            // An imported or AI-adapted recipe in a search index is a privacy defect, not a ranking one.
            return $"a recipe from '{Source}' is never indexed";
        }

        if (Slug.Length is 0 or > ProjectionLengths.Slug || Title.Length is 0 or > ProjectionLengths.Title
            || Summary?.Length > ProjectionLengths.Summary || Difficulty?.Length > ProjectionLengths.Code)
        {
            return "a slug, title, summary or difficulty outside Recipes' own bounds";
        }

        return Revision < 0 ? "a negative revision" : null;
    }
}

/// <summary>
/// A recipe that has left the public, as Recipes' <c>RecipeHidden</c> says it (RP.3.2): its copy is deleted and a
/// tombstone written at this revision, so a publication delivered after the hiding cannot put it back.
/// </summary>
internal sealed record RecipeRemoval(Guid RecipeId, long Revision, string State, DateTimeOffset RemovedAt)
{
    public static RecipeRemoval From(RecipeHiddenV1 message) => new(
        message.RecipeId, message.Revision, message.State ?? string.Empty, message.HiddenAt);

    /// <summary>Why it cannot be applied, or null when it can.</summary>
    public string? Problem()
    {
        if (RecipeId == Guid.Empty)
        {
            return "no recipe id";
        }

        if (State.Length is 0 or > ProjectionLengths.Code)
        {
            return "a state outside Recipes' own bounds";
        }

        return Revision < 0 ? "a negative revision" : null;
    }
}

/// <summary>An ingredient's copy as Catalog's message or read gives it.</summary>
internal sealed record IngredientUpdate(
    Guid IngredientId, string Key, string State, Guid? MergedIntoId, int Version, IReadOnlyList<string> Words)
{
    public static IngredientUpdate From(
        Guid id, string? key, string? state, Guid? mergedIntoId, int version, IEnumerable<IngredientWordV1?>? words) => new(
        id,
        key ?? string.Empty,
        state ?? string.Empty,

        // Only a merged ingredient answers as another; a survivor's id on anything else is not read.
        state == IngredientStates.Merged && mergedIntoId != Guid.Empty ? mergedIntoId : null,
        version,
        [.. (words ?? [])
            .Where(word => word is not null && word.Locale == TaxonomyLocales.Default && !string.IsNullOrWhiteSpace(word.Form))
            .Select(word => word!.Form)
            .Distinct(StringComparer.Ordinal)]);

    public string? Problem() =>
        IngredientId == Guid.Empty || Key.Length is 0 or > ProjectionLengths.Key || State.Length is 0 or > ProjectionLengths.Code
            ? "an ingredient without an id, a key or a state"
            : null;
}

/// <summary>What writing Search's copy of a term did.</summary>
/// <param name="Changed">Whether the copy now says anything it did not say before.</param>
/// <param name="Reindex">
/// Whether the recipes carrying the term have to be written to the index again: its name, its key, its facet, its
/// state or its merge changed. An editor's landing copy is in no document, so writing a paragraph does not re-index a
/// library (AD-04, RP.4.5).
/// </param>
internal readonly record struct TermWriteOutcome(bool Changed, bool Reindex)
{
    public static TermWriteOutcome Unchanged => new(false, false);
}

/// <summary>
/// Where the hub of a merged term's key now is (AD-04, RP.4.5): the term that answers for it, so a reader of the old
/// address is sent to the new one.
/// </summary>
/// <param name="Facet">The survivor's facet, which is the merged term's own.</param>
/// <param name="Key">The survivor's key: the second segment of the address to redirect to.</param>
/// <param name="State">The survivor's state; a survivor that has since been retired has no hub to send anyone to.</param>
internal sealed record MergedTermRecord(string Facet, string Key, string State);

/// <summary>
/// A taxonomy term's copy as Catalog's message or read gives it, with the default locale's words and — where an
/// editor has written them — the landing copy of the hub that browses it (AD-04, RP.4.5).
/// </summary>
internal sealed record TermUpdate(
    Guid TermId,
    string Facet,
    string Key,
    string State,
    int Version,
    string? Name,
    Guid? MergedIntoId = null,
    string? Lede = null,
    IReadOnlyList<string>? Paragraphs = null)
{
    public static TermUpdate From(
        Guid id,
        string? facet,
        string? key,
        string? state,
        int version,
        IEnumerable<TaxonomyTermNameV1?>? names,
        Guid? mergedIntoId = null)
    {
        var words = (names ?? []).FirstOrDefault(name => name?.Locale == TaxonomyLocales.Default);

        return new(
            id,
            facet ?? string.Empty,
            key ?? string.Empty,
            state ?? string.Empty,
            version,
            words?.Name is { } name ? name[..Math.Min(name.Length, ProjectionLengths.TermName)] : null,
            mergedIntoId,
            words?.Lede is { } lede ? lede[..Math.Min(lede.Length, ProjectionLengths.Lede)] : null,

            // Never an empty list: no copy is null, so a hub reads "nobody has written any" and falls back rather
            // than drawing a heading over nothing.
            words?.Paragraphs is { Count: > 0 } paragraphs ? [.. paragraphs.Where(each => !string.IsNullOrWhiteSpace(each))] : null);
    }

    public string? Problem() =>
        TermId == Guid.Empty || Facet.Length is 0 or > ProjectionLengths.Code || Key.Length is 0 or > ProjectionLengths.Key
            || State.Length is 0 or > ProjectionLengths.Code
            ? "a term without an id, a facet, a key or a state"

            // A merge is acted on: a term merged into itself would have this copy rewriting its own references in a
            // circle, and one that says `merged` with nowhere to go would lose every recipe that carried it.
            : MergedIntoId == TermId ? "a term merged into itself"
            : State == TaxonomyTermStates.Merged && MergedIntoId is null ? "a term merged into nothing"
            : null;
}

/// <summary>
/// A snapshot of the view leaderboard as Recipes' <c>RecipeViewsRanked</c> gives it (RP.1.17, PC-202), checked
/// before Search's copy is replaced with it.
/// </summary>
/// <param name="WindowStart">The start of the window Recipes counted.</param>
/// <param name="WindowEnd">Its end.</param>
/// <param name="ComputedAt">When Recipes counted it; a snapshot no newer than the copy's changes nothing.</param>
/// <param name="Partial">Whether Recipes read part of the window only.</param>
/// <param name="Counts">Each recipe's views, one entry per recipe.</param>
internal sealed record ViewRankingUpdate(
    DateTimeOffset WindowStart,
    DateTimeOffset WindowEnd,
    DateTimeOffset ComputedAt,
    bool Partial,
    IReadOnlyDictionary<Guid, int> Counts)
{
    /// <summary>
    /// How many recipes one snapshot may name before Search refuses it: Recipes' own ceiling with room to spare, so
    /// a producer that one day sends more is a defect reported rather than a table filled.
    /// </summary>
    public const int MaxRecipes = 2_000;

    public static ViewRankingUpdate From(RecipeViewsRankedV1 message)
    {
        ArgumentNullException.ThrowIfNull(message);

        // A recipe named twice keeps its highest count, and a count below zero is not one: the producer's outbox
        // wrote this, and it is still checked (.claude/rules/messaging.md, "Consuming").
        var counts = new Dictionary<Guid, int>();
        foreach (var entry in message.Recipes ?? [])
        {
            if (entry is null || entry.RecipeId == Guid.Empty || entry.Views <= 0)
            {
                continue;
            }

            counts[entry.RecipeId] = Math.Max(counts.GetValueOrDefault(entry.RecipeId), entry.Views);
        }

        return new ViewRankingUpdate(message.WindowStart, message.WindowEnd, message.ComputedAt, message.Partial, counts);
    }

    public string? Problem() => WindowEnd <= WindowStart
        ? "a view ranking whose window ends before it starts"
        : Counts.Count > MaxRecipes
            ? $"a view ranking naming {Counts.Count} recipes, past the {MaxRecipes} Search holds"
            : null;
}

/// <summary>One recipe the trending pass weighs: its week's views and when it was published (RP.1.17, PC-203).</summary>
internal sealed record TrendingCandidate(Guid RecipeId, int Views, DateTimeOffset PublishedAt);

/// <summary>One recipe's place in the trending row, as the pass worked it out.</summary>
internal sealed record TrendingPlace(Guid RecipeId, int Rank, double Score);

/// <summary>
/// One recipe's rating figures, as Community's <c>RecipeRatingChanged</c> describes them (CM-03, RP.3.7).
/// </summary>
/// <param name="RecipeId">The recipe rated.</param>
/// <param name="Revision">Its place in the recipe's sequence; higher is newer.</param>
/// <param name="Average">The mean as Community worked it out, or null for a recipe nobody has rated.</param>
/// <param name="RatingCount">How many accounts have rated it.</param>
/// <param name="ReviewCount">How many of those carry words a moderator has published.</param>
internal sealed record RatingUpdate(
    Guid RecipeId, long Revision, decimal? Average, int RatingCount, int ReviewCount)
{
    public static RatingUpdate From(PantryCooks.Community.Contracts.RecipeRatingChangedV1 message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return new RatingUpdate(
            message.RecipeId, message.Revision, message.Average, message.RatingCount, message.ReviewCount);
    }

    /// <summary>
    /// Why these figures cannot be copied, or null when they can. The producer's outbox wrote them and they are
    /// still checked (<c>.claude/rules/messaging.md</c>, "Consuming"): an average outside one to five, or one that
    /// disagrees with its own count, is a defect no retry will cure, and a card drawing it would be worse than a
    /// card drawing none.
    /// </summary>
    public string? Problem() =>
        RecipeId == Guid.Empty ? "it names no recipe"
        : Revision <= 0 ? "its revision is not one"
        : RatingCount < 0 ? "its rating count is not one"
        : ReviewCount < 0 || ReviewCount > RatingCount ? "it has more reviews than ratings"
        : Average is { } average && (average < 1m || average > 5m) ? "its average is not a rating"
        : Average is null && RatingCount > 0 ? "it counts ratings and has no average"
        : Average is not null && RatingCount == 0 ? "it has an average and counts no ratings"
        : null;
}
