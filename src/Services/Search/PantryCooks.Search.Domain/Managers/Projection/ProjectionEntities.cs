namespace PantryCooks.Search.Domain.Managers.Projection;

/// <summary>
/// Search's copy of one published recipe, as Recipes' last <c>RecipeVersionPublished</c> described it (RP.1.13,
/// PC-177). The index is built from this and only this, so it can be rebuilt without asking Recipes, and the engine
/// is disposable.
/// </summary>
/// <remarks>
/// Published content: there is no author key, because Recipes sends none (PC-181), and no query filter, because every
/// row is already what any visitor may read. A recipe that is not published is never sent, so it is never here.
/// </remarks>
public sealed class RecipeDocument
{
    public Guid RecipeId { get; set; }

    /// <summary>The revision of the message this row was written from; an older one is ignored.</summary>
    public long Revision { get; set; }

    /// <summary>
    /// The shape of the copy this row was written to (<see cref="ProjectionShape.CopyVersion"/>, RP.1.16): what lets
    /// a row written before a fact existed be filled in from Recipes without waiting for the recipe to change.
    /// </summary>
    public int CopyVersion { get; set; }

    public string Slug { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Summary { get; set; }

    /// <summary>One of Recipes' public sources.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Every ingredient line, as JSON (<see cref="DocumentLine"/>).</summary>
    public string IngredientLines { get; set; } = "[]";

    public int? TotalMinutes { get; set; }

    public string? Difficulty { get; set; }

    public bool Tested { get; set; }

    /// <summary>The card's picture, as JSON (<see cref="DocumentPicture"/>), or null.</summary>
    public string? HeroPicture { get; set; }

    /// <summary>
    /// Every diet tag in effect, as JSON (<see cref="DocumentTag"/>), as Recipes computed it (RP.1.16, PC-196);
    /// <c>[]</c> from a message that carried none, which reads as nothing known — never as suitable.
    /// </summary>
    public string DietTags { get; set; } = "[]";

    /// <summary>Every allergen flag in effect, as JSON, likewise.</summary>
    public string AllergenTags { get; set; } = "[]";

    public DateTimeOffset PublishedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>When Search applied the message.</summary>
    public DateTimeOffset ReceivedAt { get; set; }

    public ICollection<RecipeDocumentTerm> Terms { get; } = [];
}

/// <summary>A taxonomy term a recipe is described by: what a term's rename finds the recipes to index again by.</summary>
public sealed class RecipeDocumentTerm
{
    public Guid RecipeId { get; set; }

    public Guid TermId { get; set; }

    /// <summary>Its place in the recipe's message, so the tags keep the editors' order.</summary>
    public int Position { get; set; }
}

/// <summary>
/// Search's copy of one of Catalog's canonical ingredients: its key, its state and its words in the default locale,
/// which are the synonyms (PC-180). Platform reference data.
/// </summary>
public sealed class SearchIngredient
{
    public Guid IngredientId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    public int Version { get; set; }

    /// <summary>
    /// The ingredient a merged one answers as, or null unless its state is merged (RP.1.15): a recipe line whose parse
    /// named the duplicate is still a line of the survivor when a search includes or leaves it out.
    /// </summary>
    public Guid? MergedIntoId { get; set; }

    /// <summary>Its words in their matching form, as a JSON array of strings.</summary>
    public string Words { get; set; } = "[]";
}

/// <summary>
/// One of an ingredient's words, a row of its own (RP.1.15): what a search's "include chicken thighs" or "leave out
/// mushrooms" is looked up by, so a request reads the few ingredients it names rather than the whole catalogue.
/// Written with <see cref="SearchIngredient.Words"/>, from the same message, and never apart from it.
/// </summary>
public sealed class SearchIngredientWord
{
    /// <summary>The word in its matching form.</summary>
    public string Word { get; set; } = string.Empty;

    public Guid IngredientId { get; set; }
}

/// <summary>Search's copy of one of Catalog's taxonomy terms: what a tag reads in the index. Platform reference data.</summary>
public sealed class SearchTerm
{
    public Guid TermId { get; set; }

    public string Facet { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    public int Version { get; set; }

    /// <summary>
    /// The term a merged one answers as, or null unless its state is merged (AD-04, RP.4.5): a recipe whose terms a
    /// message in flight wrote after the merge arrived is still read as the survivor's, and the hub the merged term
    /// had is answered with a redirect to the survivor's.
    /// </summary>
    public Guid? MergedIntoId { get; set; }

    /// <summary>Its name in the default locale, or null when Catalog gave none.</summary>
    public string? Name { get; set; }

    /// <summary>
    /// The sentence an editor wrote under the title of the hub that browses this term (AD-04, RP.4.5), or null where
    /// nobody has written one — in which case the hub falls back to <c>HubCopy</c>'s written words and then to the
    /// composed ones (PC-213, PC-214).
    /// </summary>
    public string? Lede { get; set; }

    /// <summary>That hub's landing copy as a JSON array of strings, or null where none is written.</summary>
    public string? Paragraphs { get; set; }
}

/// <summary>
/// The shape of Search's own copy of a recipe (RP.1.16, PC-198), raised when the copy gains a fact its producer's
/// message already carried but a row already written cannot hold — a recipe's diet tags and allergen flags.
/// </summary>
/// <remarks>
/// <para>
/// Recipes' events keep the copy current, but only for a recipe that changes: a recipe published a year ago sends
/// nothing, so its row would hold no tags and answer no diet facet. A raised version is therefore two things: the
/// recipe fill is <b>named</b> for it (<see cref="BackfillProgress.RecipesFill"/>), so it runs once more and reads
/// every published recipe again from Recipes; and a page of that fill is applied even though its revision is the one
/// the row already holds, because the row is of the older shape.
/// </para>
/// <para>1: RP.1.13's copy. 2: RP.1.16's diet tags and allergen flags.</para>
/// </remarks>
public static class ProjectionShape
{
    public const int CopyVersion = 2;
}

/// <summary>
/// How far a backfill has read (PC-179): written in the same transaction as each page it applies, so a fill that fails
/// or restarts part-way resumes where it stopped, and one that finished is never run again.
/// </summary>
public sealed class BackfillProgress
{
    /// <summary>What is being filled: <see cref="RecipesBackfill"/>, or an index rebuild's <see cref="IndexRebuild"/>.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The last id read, to ask after next; null before the first page.</summary>
    public Guid? ResumeAfter { get; set; }

    /// <summary>When the last page was applied, or null while the fill is unfinished.</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public const string RecipesBackfill = "recipes";

    /// <summary>
    /// The fill of the recipes for one shape of Search's copy (RP.1.16): <c>recipes</c> for the first, which keeps
    /// the row RP.1.13 wrote, and <c>recipes-v2</c> for the next. A shape that gains a fact every message already
    /// carries is filled from Recipes once more, resumably, by the same rule as the first fill
    /// (<see cref="ProjectionShape.CopyVersion"/>).
    /// </summary>
    public static string RecipesFill(int copyVersion) => copyVersion <= 1
        ? RecipesBackfill
        : "recipes-v" + copyVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The Worker's rebuild of every document for one version of the document's shape (RP.1.15): <c>index-v2</c>. A
    /// shape that gains a field the engine filters on is rebuilt from the copy once, resumably, by the same rule as a
    /// fill (<c>SearchIndexSchema.DocumentVersion</c>).
    /// </summary>
    public static string IndexRebuild(int documentVersion) =>
        "index-v" + documentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>One ingredient line in <see cref="RecipeDocument.IngredientLines"/>.</summary>
public sealed record DocumentLine(string Text, Guid? IngredientId);

/// <summary>
/// One diet tag or allergen flag in <see cref="RecipeDocument.DietTags"/> or <see cref="RecipeDocument.AllergenTags"/>
/// (RP.1.16): the state Recipes says is in effect. A state Search has not been taught matches no facet, which is the
/// safe answer — never "free of", never "suitable".
/// </summary>
public sealed record DocumentTag(string Key, string State);

/// <summary>The card's picture in <see cref="RecipeDocument.HeroPicture"/>.</summary>
public sealed record DocumentPicture(
    Guid AssetId, int Width, int Height, string? AltText, IReadOnlyList<DocumentRendition> Renditions);

/// <summary>One rendition of <see cref="DocumentPicture"/>.</summary>
public sealed record DocumentRendition(Guid Id, string Format, string MediaType, int Width, int Height);

/// <summary>
/// Search's copy of how often one published recipe was viewed over the window Recipes last counted (RP.1.17,
/// PC-202), from <c>Recipes.RecipeViewsRanked</c>. Replaced whole by each snapshot, so this table is the leaderboard
/// and never a running total.
/// </summary>
/// <remarks>
/// Published content, and a count of actions: no account, no household, nothing about any person. Recipes names only
/// recipes it publishes, and a row is kept only for a recipe Search's own copy holds.
/// </remarks>
public sealed class RecipeViewCount
{
    public Guid RecipeId { get; set; }

    /// <summary>How many times its page was served in the window, as Recipes' funnel counted it.</summary>
    public int Views { get; set; }
}

/// <summary>
/// How far Search's copy of the view leaderboard has got: the snapshot it was written from (RP.1.17, PC-202). One
/// row, so an older snapshot delivered late is recognised and ignored.
/// </summary>
public sealed class ViewRankingState
{
    /// <summary>Always <see cref="Singleton"/>: the leaderboard is one thing, not one per anything.</summary>
    public string Name { get; set; } = Singleton;

    public DateTimeOffset WindowStart { get; set; }

    public DateTimeOffset WindowEnd { get; set; }

    /// <summary>When Recipes counted the snapshot this copy was written from; higher is newer.</summary>
    public DateTimeOffset ComputedAt { get; set; }

    /// <summary>Whether that snapshot had read part of its window only.</summary>
    public bool Partial { get; set; }

    public const string Singleton = "views";
}

/// <summary>
/// One recipe's place in the trending row, as Search's Worker last worked it out (RP.1.17, PC-203). Written whole by
/// each pass: the row a home page draws is a read of this table in <see cref="Rank"/> order and nothing else, so a
/// home page costs no ranking arithmetic and no call to the engine.
/// </summary>
public sealed class TrendingRecipe
{
    public Guid RecipeId { get; set; }

    /// <summary>Its place, from 1.</summary>
    public int Rank { get; set; }

    /// <summary>The score it was placed by, kept so a pass can be read and explained.</summary>
    public double Score { get; set; }

    /// <summary>When the pass that wrote it ran.</summary>
    public DateTimeOffset ComputedAt { get; set; }
}

/// <summary>
/// A recipe that has left the public (RP.3.2): moderation hid it, or an editor retired it. The copy's row is deleted
/// with it, so every read of the copy — a search, a hub, the home feed, a rebuild — leaves it out without asking;
/// this is the tombstone that keeps it out.
/// </summary>
/// <remarks>
/// Without it, a <c>RecipeVersionPublished</c> still in flight when the recipe was hidden would be delivered after
/// the hiding, find no row, and write the recipe back into the index. The revision is the same sequence as its
/// publications, so an older message is recognised and ignored, and a genuine later publication — a recipe moderation
/// let back — is newer and wins.
/// </remarks>
public sealed class RemovedRecipe
{
    public Guid RecipeId { get; set; }

    /// <summary>The revision of the message that said it had gone; higher is newer.</summary>
    public long Revision { get; set; }

    /// <summary>What Recipes said it now is: <c>hidden</c> or <c>retired</c>.</summary>
    public required string State { get; set; }

    /// <summary>When Search was told.</summary>
    public DateTimeOffset RemovedAt { get; set; }
}

/// <summary>
/// Search's copy of one recipe's rating figures, as Community's last <c>RecipeRatingChanged</c> described them
/// (CM-03, RP.3.7): the stars and the count every card draws.
/// </summary>
/// <remarks>
/// <para>
/// A row of its own rather than columns on <see cref="RecipeDocument"/>, because the two have different lives: a
/// recipe hidden loses its document and a cook's rating of it did not go anywhere, so a recipe published again has
/// its stars rather than having lost them. It is also why a rating may arrive before Search has heard of the recipe
/// — the row is kept and the document is built from it when the recipe does arrive.
/// </para>
/// <para>
/// Published content: an average is nobody's, and Community sends no author with it.
/// </para>
/// </remarks>
public sealed class RecipeRating
{
    public Guid RecipeId { get; set; }

    /// <summary>The revision of the message this row was written from; an older one is ignored.</summary>
    public long Revision { get; set; }

    /// <summary>
    /// The mean of every rating as Community worked it out, or null for a recipe nobody has rated — which is never
    /// 0, because nobody rated it nought.
    /// </summary>
    public decimal? Average { get; set; }

    public int RatingCount { get; set; }

    /// <summary>How many of those ratings carry words a moderator has published.</summary>
    public int ReviewCount { get; set; }

    /// <summary>When Search applied the message.</summary>
    public DateTimeOffset ReceivedAt { get; set; }
}
