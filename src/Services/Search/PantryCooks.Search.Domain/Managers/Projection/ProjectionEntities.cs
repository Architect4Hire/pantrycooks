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

    /// <summary>Its words in their matching form, as a JSON array of strings.</summary>
    public string Words { get; set; } = "[]";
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
    /// <summary>What is being filled: <see cref="RecipesBackfill"/>.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The last id read, to ask after next; null before the first page.</summary>
    public Guid? ResumeAfter { get; set; }

    /// <summary>When the last page was applied, or null while the fill is unfinished.</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public const string RecipesBackfill = "recipes";
}

/// <summary>One ingredient line in <see cref="RecipeDocument.IngredientLines"/>.</summary>
public sealed record DocumentLine(string Text, Guid? IngredientId);

/// <summary>The card's picture in <see cref="RecipeDocument.HeroPicture"/>.</summary>
public sealed record DocumentPicture(
    Guid AssetId, int Width, int Height, string? AltText, IReadOnlyList<DocumentRendition> Renditions);

/// <summary>One rendition of <see cref="DocumentPicture"/>.</summary>
public sealed record DocumentRendition(Guid Id, string Format, string MediaType, int Width, int Height);
