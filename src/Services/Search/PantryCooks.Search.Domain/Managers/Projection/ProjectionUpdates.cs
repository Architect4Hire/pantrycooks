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

/// <summary>A taxonomy term's copy as Catalog's message or read gives it.</summary>
internal sealed record TermUpdate(Guid TermId, string Facet, string Key, string State, int Version, string? Name)
{
    public static TermUpdate From(Guid id, string? facet, string? key, string? state, int version, IEnumerable<TaxonomyTermNameV1?>? names) => new(
        id,
        facet ?? string.Empty,
        key ?? string.Empty,
        state ?? string.Empty,
        version,
        (names ?? []).FirstOrDefault(name => name?.Locale == TaxonomyLocales.Default)?.Name is { } name
            ? name[..Math.Min(name.Length, ProjectionLengths.TermName)]
            : null);

    public string? Problem() =>
        TermId == Guid.Empty || Facet.Length is 0 or > ProjectionLengths.Code || Key.Length is 0 or > ProjectionLengths.Key
            || State.Length is 0 or > ProjectionLengths.Code
            ? "a term without an id, a facet, a key or a state"
            : null;
}
