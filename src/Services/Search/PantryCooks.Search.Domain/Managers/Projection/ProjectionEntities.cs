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

    /// <summary>Its name in the default locale, or null when Catalog gave none.</summary>
    public string? Name { get; set; }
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
    /// The Worker's rebuild of every document for one version of the document's shape (RP.1.15): <c>index-v2</c>. A
    /// shape that gains a field the engine filters on is rebuilt from the copy once, resumably, by the same rule as a
    /// fill (<c>SearchIndexSchema.DocumentVersion</c>).
    /// </summary>
    public static string IndexRebuild(int documentVersion) =>
        "index-v" + documentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>One ingredient line in <see cref="RecipeDocument.IngredientLines"/>.</summary>
public sealed record DocumentLine(string Text, Guid? IngredientId);

/// <summary>The card's picture in <see cref="RecipeDocument.HeroPicture"/>.</summary>
public sealed record DocumentPicture(
    Guid AssetId, int Width, int Height, string? AltText, IReadOnlyList<DocumentRendition> Renditions);

/// <summary>One rendition of <see cref="DocumentPicture"/>.</summary>
public sealed record DocumentRendition(Guid Id, string Format, string MediaType, int Width, int Height);
