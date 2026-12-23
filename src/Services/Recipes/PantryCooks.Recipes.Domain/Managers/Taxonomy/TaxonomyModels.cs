using PantryCooks.Catalog.Contracts;

namespace PantryCooks.Recipes.Domain.Managers.Taxonomy;

/// <summary>
/// A recipe's terms as an editor sends them (RC-06): for each facet, the keys of the managed terms it has, in the
/// order the editor ranks them — the first cuisine named is the one the recipe is most. Every key must be a term on
/// Catalog's managed list (<c>GET /api/v1/catalog/taxonomy</c>); there is no free-text tag.
/// </summary>
/// <remarks>
/// Each list holds at most <see cref="RecipeTaxonomyLimits.MaxTermsPerFacet"/> keys, each named once. A key is the
/// term's key exactly — <c>middle-eastern</c>, not "Middle Eastern" — because it is what never changes when a term is
/// renamed. A retired term the recipe already has may be sent back and is kept; one it does not have is refused.
/// </remarks>
/// <param name="Cuisines">Cuisine keys: <c>italian</c>.</param>
/// <param name="Courses">Course keys: <c>main-dish</c>.</param>
/// <param name="MealTypes">Meal type keys: <c>dinner</c>.</param>
/// <param name="Occasions">Occasion keys: <c>weeknight</c>.</param>
/// <param name="Seasons">Season keys: <c>fall</c>.</param>
/// <param name="MainIngredients">
/// Main ingredient keys: <c>chicken</c>. A label to browse by, never a canonical ingredient: nothing about allergens
/// or a pantry is decided from it.
/// </param>
/// <param name="Techniques">Technique keys: <c>braising</c>.</param>
/// <param name="Equipment">Equipment keys: <c>dutch-oven</c>.</param>
public sealed record RecipeTaxonomyViewModel(
    IReadOnlyList<string?>? Cuisines = null,
    IReadOnlyList<string?>? Courses = null,
    IReadOnlyList<string?>? MealTypes = null,
    IReadOnlyList<string?>? Occasions = null,
    IReadOnlyList<string?>? Seasons = null,
    IReadOnlyList<string?>? MainIngredients = null,
    IReadOnlyList<string?>? Techniques = null,
    IReadOnlyList<string?>? Equipment = null);

/// <summary>What a recipe's terms may be.</summary>
public static class RecipeTaxonomyLimits
{
    /// <summary>
    /// Terms of one facet on one recipe. Enough for a fusion dish's cuisines or a dish that is a side and a main; a
    /// recipe tagged with a whole facet is describing nothing.
    /// </summary>
    public const int MaxTermsPerFacet = 10;
}

/// <summary>One of a recipe's terms, as a page draws it.</summary>
/// <param name="Key">The term's key, which a hub's URL is built from (BR-02).</param>
/// <param name="Name">Its words, as Catalog names it today.</param>
public sealed record RecipeTermServiceModel(string Key, string Name);

/// <summary>
/// A recipe's terms as a public page draws them (RC-06), in the order its editor ranked them within each facet; a
/// facet the recipe has none of is an empty list. A retired term is not here: it is no longer offered, and a page
/// does not show a term a visitor cannot browse by (PC-132).
/// </summary>
public sealed record RecipeTaxonomyServiceModel(
    IReadOnlyList<RecipeTermServiceModel> Cuisines,
    IReadOnlyList<RecipeTermServiceModel> Courses,
    IReadOnlyList<RecipeTermServiceModel> MealTypes,
    IReadOnlyList<RecipeTermServiceModel> Occasions,
    IReadOnlyList<RecipeTermServiceModel> Seasons,
    IReadOnlyList<RecipeTermServiceModel> MainIngredients,
    IReadOnlyList<RecipeTermServiceModel> Techniques,
    IReadOnlyList<RecipeTermServiceModel> Equipment);

/// <summary>One of a recipe's terms as its editors see it.</summary>
/// <param name="Key">The key to send back on the next save to keep it.</param>
/// <param name="Name">Its words, as Catalog names it today.</param>
/// <param name="Retired">
/// True when Catalog no longer offers it. The recipe keeps it while a save sends it back, and a public page does not
/// show it; once a save leaves it out it cannot be added again (PC-131, PC-132).
/// </param>
public sealed record AdminRecipeTermServiceModel(string Key, string Name, bool Retired);

/// <summary>A recipe's terms as its editors see it, every one of them, retired ones included.</summary>
public sealed record AdminRecipeTaxonomyServiceModel(
    IReadOnlyList<AdminRecipeTermServiceModel> Cuisines,
    IReadOnlyList<AdminRecipeTermServiceModel> Courses,
    IReadOnlyList<AdminRecipeTermServiceModel> MealTypes,
    IReadOnlyList<AdminRecipeTermServiceModel> Occasions,
    IReadOnlyList<AdminRecipeTermServiceModel> Seasons,
    IReadOnlyList<AdminRecipeTermServiceModel> MainIngredients,
    IReadOnlyList<AdminRecipeTermServiceModel> Techniques,
    IReadOnlyList<AdminRecipeTermServiceModel> Equipment);

// Domain records: what Business and the DataLayer pass between them. Never EF entities, never HTTP shapes.

/// <summary>One key a request named, where it named it, before it is looked up.</summary>
/// <param name="Facet">The facet the field is for.</param>
/// <param name="Key">The key, trimmed and well formed.</param>
/// <param name="Path">The request field it came from: <c>taxonomy.cuisines[0]</c>.</param>
/// <param name="Position">Its place in its facet's list, from 1.</param>
internal sealed record RequestedTerm(string Facet, string Key, string Path, int Position);

/// <summary>
/// A projected term, as a save is checked against it: the one a key names, or the one that stands for it since its
/// editors merged it away (RP.4.5).
/// </summary>
/// <param name="Id">The term to write: the survivor's, for a merged key.</param>
/// <param name="Facet">Its facet.</param>
/// <param name="Key">The key as it was asked for, which for a merged term is not the survivor's own.</param>
/// <param name="State">The state of the term to write.</param>
internal sealed record ProjectedTermRecord(Guid Id, string Facet, string Key, string State);

/// <summary>One term to write on a recipe, checked: on the managed list, and offered or already the recipe's.</summary>
internal sealed record RecipeTermDraft(Guid TermId, int Position);

/// <summary>One of a recipe's terms as a repository reads it.</summary>
/// <param name="TermId">Catalog's term id.</param>
/// <param name="Facet">Its facet.</param>
/// <param name="Key">Its key.</param>
/// <param name="Name">Its words in the default locale.</param>
/// <param name="State">Its state in the projection.</param>
/// <param name="Position">Its place among the recipe's terms of that facet.</param>
internal sealed record RecipeTermRecord(Guid TermId, string Facet, string Key, string Name, string State, int Position);

/// <summary>What applying one published term did.</summary>
public enum TermApplication
{
    /// <summary>The projection now holds it.</summary>
    Applied,

    /// <summary>The projection already held this version or a newer one; nothing changed.</summary>
    AlreadyCurrent,

    /// <summary>
    /// The term cannot be kept — no id, a facet, key or state missing or too long, no version, a bad name — and never
    /// will be, however often it is delivered. A producer defect: its consumer dead-letters it with the reason.
    /// </summary>
    Unprojectable,
}

/// <summary>
/// One term as Catalog published it, from an event or the backfill read, ready to apply to the projection.
/// </summary>
internal sealed record TermUpdate(
    Guid TermId, string Facet, string Key, string State, int Version, IReadOnlyList<TermNameUpdate> Names,
    Guid? MergedIntoId)
{
    /// <summary>
    /// The survivor a producer named, read only of a term that says it is merged: on any other it means nothing, and
    /// a rewrite must never start from a word this service was not told.
    /// </summary>
    public static Guid? SurvivorOf(string? state, Guid? mergedIntoId) =>
        state == TaxonomyTermStates.Merged && mergedIntoId is { } into && into != Guid.Empty ? into : null;
}

/// <summary>A term's words in one locale.</summary>
internal sealed record TermNameUpdate(string Locale, string Name);
