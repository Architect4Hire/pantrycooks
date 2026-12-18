using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Pictures;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// A recipe's title, slug, summary and pictures as Business has checked them: everything a write needs, with the
/// slug already normalised and every picture already known to be ready.
/// </summary>
/// <param name="Title">The title, trimmed.</param>
/// <param name="Slug">The slug, well formed, or null to leave the recipe's own alone (a save that is not a rename).</param>
/// <param name="Summary">The summary, trimmed, or null.</param>
/// <param name="HeroPictureAssetId">A ready recipe photograph, or null.</param>
/// <param name="GalleryAssetIds">Ready recipe photographs in order, each named once.</param>
/// <param name="IngredientGroups">
/// Its ingredient groups in order with the lines in each, never empty when it is given at all — and
/// <b>null to leave the recipe's groups, lines and steps exactly as they are</b> (PC-116).
/// </param>
/// <param name="StepGroups">Its step groups in order with the steps in each, by the same rule.</param>
/// <param name="Facts">Its times, yield and difficulty, checked; what is null is written as null (PC-126).</param>
/// <param name="Terms">
/// Its taxonomy terms, each on the managed list and offered or already the recipe's; the recipe's terms become
/// exactly these (PC-131).
/// </param>
internal sealed record RecipeContent(
    string Title,
    string? Slug,
    string? Summary,
    Guid? HeroPictureAssetId,
    IReadOnlyList<Guid> GalleryAssetIds,
    IReadOnlyList<RecipeIngredientGroupDraft>? IngredientGroups,
    IReadOnlyList<RecipeStepGroupDraft>? StepGroups,
    RecipeFacts Facts,
    IReadOnlyList<RecipeTermDraft> Terms);

/// <summary>
/// Who wrote a new recipe and where it came from: decided by the server when the recipe is created and never again
/// (PC-134, PC-135). Never from a request.
/// </summary>
/// <param name="AuthorAccountId">The account of the session that created it, or null when there was none.</param>
/// <param name="Source">One of <see cref="RecipeSources"/>, decided by the route that created it.</param>
internal sealed record RecipeOrigin(Guid? AuthorAccountId, string Source);

/// <summary>
/// One ingredient group as Business has checked it: the group it is, or null for one to be created, the name to
/// write, and the lines to put in it. Its position is where it sits in the list that holds it.
/// </summary>
/// <param name="Id">The group this keeps, or null to add one.</param>
/// <param name="Name">The heading, trimmed, or null for an unnamed group.</param>
/// <param name="Lines">The lines in it, in order; empty for a group with none.</param>
internal sealed record RecipeIngredientGroupDraft(
    Guid? Id, string? Name, IReadOnlyList<RecipeIngredientLineDraft> Lines);

/// <summary>One step group as Business has checked it, with the steps to put in it.</summary>
/// <param name="Id">The group this keeps, or null to add one.</param>
/// <param name="Name">The heading, trimmed, or null for an unnamed group.</param>
/// <param name="Steps">The steps in it, in order; empty for a group with none.</param>
internal sealed record RecipeStepGroupDraft(Guid? Id, string? Name, IReadOnlyList<RecipeStepDraft> Steps);

/// <summary>One ingredient line as Business has checked it.</summary>
/// <param name="Id">The line this keeps, or null to add one.</param>
/// <param name="Text">The line as its author typed it, trimmed.</param>
/// <param name="Parse">
/// The parse to write (RP.1.8), or null to leave the line's own alone — a person's confirmation of a line whose text
/// this save does not change (PC-145).
/// </param>
internal sealed record RecipeIngredientLineDraft(Guid? Id, string Text, LineParse? Parse = null);

/// <summary>
/// One step as Business has checked it: every reference here names a line this same save keeps, because a
/// reference to a line the save removes has already been dropped and reported (PC-118).
/// </summary>
/// <param name="Id">The step this keeps, or null to add one.</param>
/// <param name="Text">What to do, trimmed.</param>
/// <param name="PictureAssetId">A ready recipe photograph, or null.</param>
/// <param name="TimerSeconds">A timer in seconds, within its bounds, or null.</param>
/// <param name="IngredientLineIds">The lines it uses, each named once and each surviving this save.</param>
internal sealed record RecipeStepDraft(
    Guid? Id,
    string Text,
    Guid? PictureAssetId,
    int? TimerSeconds,
    IReadOnlyList<Guid> IngredientLineIds);

/// <summary>One ingredient group as a repository reads it, in position order.</summary>
/// <param name="Id">The group, stable for its life.</param>
/// <param name="Name">The name an editor typed, or null.</param>
/// <param name="Lines">The lines in it, in position order.</param>
internal sealed record RecipeIngredientGroupRecord(
    Guid Id, string? Name, IReadOnlyList<RecipeIngredientLineRecord> Lines);

/// <summary>One step group as a repository reads it, in position order.</summary>
/// <param name="Id">The group, stable for its life.</param>
/// <param name="Name">The name an editor typed, or null.</param>
/// <param name="Steps">The steps in it, in position order.</param>
internal sealed record RecipeStepGroupRecord(Guid Id, string? Name, IReadOnlyList<RecipeStepRecord> Steps);

/// <summary>One ingredient line as a repository reads it.</summary>
/// <param name="Id">The line, stable for its life; what a step's reference names.</param>
/// <param name="Text">The line as its author typed it.</param>
/// <param name="Parse">Its parse, or null for a line no save has parsed yet.</param>
internal sealed record RecipeIngredientLineRecord(Guid Id, string Text, LineParseRecord? Parse);

/// <summary>A stored parse, with the ingredient it names as a page shows it and when it was made.</summary>
/// <param name="Parse">The parse.</param>
/// <param name="Ingredient">
/// The ingredient, described from the projection; null when the line names none, or one the projection has not heard
/// of yet.
/// </param>
/// <param name="ParsedAt">When it was made.</param>
internal sealed record LineParseRecord(LineParse Parse, IngredientRef? Ingredient, DateTimeOffset? ParsedAt);

/// <summary>One line waiting in the review queue, with the recipe it is in.</summary>
internal sealed record LineReviewRecord(
    Guid RecipeId, string RecipeSlug, string RecipeTitle, int RecipeVersion, Guid LineId, string Text, LineParseRecord Parse);

/// <summary>One step as a repository reads it.</summary>
/// <param name="Id">The step, stable for its life.</param>
/// <param name="Text">What to do.</param>
/// <param name="Picture">
/// Its photograph's projected facts, or null when it has none or Media has not finished it.
/// </param>
/// <param name="TimerSeconds">Its timer in seconds, or null.</param>
/// <param name="IngredientLineIds">The lines it uses, in those lines' own order.</param>
internal sealed record RecipeStepRecord(
    Guid Id,
    string Text,
    PictureRecord? Picture,
    int? TimerSeconds,
    IReadOnlyList<Guid> IngredientLineIds);

/// <summary>Which recipe a slug names, and whether it is the one the recipe is read by now.</summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="IsCurrent">False for a retired slug, which the read answers with a redirect.</param>
internal sealed record SlugOwner(Guid RecipeId, bool IsCurrent);

/// <summary>One recipe in the editors' list, as a repository reads it.</summary>
/// <param name="Id">The recipe.</param>
/// <param name="Slug">Its current slug, which is also the list's cursor.</param>
/// <param name="Title">The title.</param>
/// <param name="Status">One of <see cref="RecipeStatuses"/>.</param>
/// <param name="HasHeroPicture">Whether it has a hero picture at all; the list does not draw it.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="CreatedAt">
/// When it was created. What the author's own list is ordered and paged by (RP.3.5): a cursor must point at
/// something that does not move, and a draft its author edits while paging would otherwise jump the cursor.
/// </param>
internal sealed record RecipeSummaryRecord(
    Guid Id,
    string Slug,
    string Title,
    string Status,
    bool HasHeroPicture,
    DateTimeOffset UpdatedAt,
    DateTimeOffset CreatedAt = default);

/// <summary>One recipe with its pictures, as a repository reads it.</summary>
/// <param name="Id">The recipe.</param>
/// <param name="Slug">Its current slug.</param>
/// <param name="RetiredSlugs">Every slug it has had before, newest first.</param>
/// <param name="Title">The title.</param>
/// <param name="Summary">The summary, or null.</param>
/// <param name="Status">One of <see cref="RecipeStatuses"/>.</param>
/// <param name="Version">The concurrency token.</param>
/// <param name="Facts">Its times, yield and difficulty as stored; there is no total among them (PC-122).</param>
/// <param name="HeroPicture">The hero picture's projected facts, or null when it has none or Media has not finished it.</param>
/// <param name="Gallery">The gallery's projected facts, in position order.</param>
/// <param name="IngredientGroups">Its ingredient groups with their lines, in position order; never empty.</param>
/// <param name="StepGroups">Its step groups with their steps, in position order; never empty.</param>
/// <param name="Terms">Its taxonomy terms in every state, by facet and then position.</param>
/// <param name="AuthorAccountId">The account that wrote it, or null (PC-134, PC-137).</param>
/// <param name="Source">One of <see cref="RecipeSources"/>.</param>
/// <param name="TestedAt">When the test kitchen marked it tested, or null.</param>
/// <param name="TesterNotes">What the kitchen found, in the tester's own words, or null (ED-01, RP.4.2).</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="PublishedAt">When it first became public, or null.</param>
internal sealed record RecipeRecord(
    Guid Id,
    string Slug,
    IReadOnlyList<string> RetiredSlugs,
    string Title,
    string? Summary,
    string Status,
    int Version,
    RecipeFacts Facts,
    PictureRecord? HeroPicture,
    IReadOnlyList<PictureRecord> Gallery,
    IReadOnlyList<RecipeIngredientGroupRecord> IngredientGroups,
    IReadOnlyList<RecipeStepGroupRecord> StepGroups,
    IReadOnlyList<RecipeTermRecord> Terms,
    Guid? AuthorAccountId,
    string Source,
    DateTimeOffset? TestedAt,
    string? TesterNotes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    IReadOnlyDictionary<Guid, IngredientFactsRecord>? IngredientFacts = null,
    IReadOnlyList<TagOverrideRecord>? TagOverrides = null)
{
    /// <summary>Every line, every group, in the order a cook reads them.</summary>
    public IReadOnlyList<RecipeIngredientLineRecord> Lines => [.. IngredientGroups.SelectMany(group => group.Lines)];
}

/// <summary>A moderator's override of one tag, as stored (RP.1.9).</summary>
internal sealed record TagOverrideRecord(
    string Tag, string State, string Reason, string LinesFingerprint, Guid? ModeratorAccountId, DateTimeOffset SetAt);

