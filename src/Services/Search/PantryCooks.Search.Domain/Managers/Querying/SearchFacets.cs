using PantryCooks.Catalog.Contracts;

namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>
/// The facets a recipe search can be narrowed by (RP.1.16, SR-03), as <c>search.html</c> lays them out: the one place
/// that says which facets exist, what each is called in a request, how many values a search may name, and which index
/// field answers it.
/// </summary>
/// <remarks>
/// <para>
/// Calories are not here: a calorie figure arrives with nutrition per serving (RP.10.11), and a facet with nothing
/// behind it would be a filter that quietly matches nothing (PC-195). <see cref="Rating"/> is here since RP.3.7,
/// which gave Search the figure — added, as PC-195 said it would be, with a new parameter and a new entry in the
/// answer's facets and nothing taken away.
/// </para>
/// <para>
/// Every facet filters <b>positively</b> — a recipe must carry the value — which is what makes the restriction safe:
/// leaving out an allergen keeps only recipes Recipes has said are <c>does-not-contain</c>, so a recipe that is not
/// confirmed is left out, and so is a document written before these fields existed (RP.1.15's <c>EXISTS</c> guard is
/// needed only for the exclusions it added).
/// </para>
/// </remarks>
public static class SearchFacets
{
    /// <summary>Total time, in bands: at most this many minutes, from the whole method.</summary>
    public const string Time = "time";

    /// <summary>A diet the recipe is suitable for.</summary>
    public const string Diet = "diet";

    /// <summary>An allergen the recipe is confirmed not to contain. "Leave out" on the page.</summary>
    public const string Without = "without";

    public const string Cuisine = "cuisine";

    public const string Course = "course";

    /// <summary>
    /// What the recipe is mostly made of, as a label to browse by — Catalog's main-ingredient terms (RP.1.18). Never
    /// a canonical ingredient: nothing about allergens or a pantry is decided from it
    /// (<c>.claude/rules/recipes.md</c>). The ingredients a recipe really has are <c>include</c> and
    /// <c>exclude</c> (RP.1.15).
    /// </summary>
    public const string MainIngredient = "mainIngredient";

    /// <summary>A reason to cook — a weeknight, Thanksgiving — from Catalog's occasion terms (RP.1.18).</summary>
    public const string Occasion = "occasion";

    public const string Equipment = "equipment";

    public const string Difficulty = "difficulty";

    /// <summary>
    /// A rating at least this good, in bands (CM-03, RP.3.7): "4 stars and up". A recipe nobody has rated is in no
    /// band — it is not good and not bad, it is unrated, and a cook asking for four stars and up is not shown it.
    /// </summary>
    public const string Rating = "rating";

    /// <summary>Every facet, in the order the filters panel shows them.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Time, Rating, Diet, Without, Cuisine, Course, MainIngredient, Occasion, Equipment, Difficulty];

    /// <summary>The facets whose values are Catalog's taxonomy terms, and the taxonomy facet each reads.</summary>
    public static IReadOnlyDictionary<string, string> TaxonomyFacetOf { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Cuisine] = TaxonomyFacets.Cuisine,
        [Course] = TaxonomyFacets.Course,
        [MainIngredient] = TaxonomyFacets.MainIngredient,
        [Occasion] = TaxonomyFacets.Occasion,
        [Equipment] = TaxonomyFacets.Equipment,
    };

    /// <summary>
    /// How many values of one facet a search may name. One for a facet that answers a single question — a time band,
    /// a cuisine — and the whole set for the two a cook stacks, every one of which must hold.
    /// </summary>
    public static int MaxValues(string facet) => facet switch
    {
        Diet => SearchDietFacet.Keys.Count,
        Without => SearchAllergenFacet.Keys.Count,
        _ => 1,
    };

    /// <summary>The index field a facet filters and counts on.</summary>
    internal static string FieldOf(string facet) => facet switch
    {
        Time => "timeBands",
        Rating => "ratingBands",
        Diet => "diets",
        Without => "freeOf",
        Difficulty => "difficulty",

        // One field for every taxonomy facet, its values "facet:key", so a facet added later needs no new field.
        _ => "termKeys",
    };

    /// <summary>
    /// The value as the index holds it. A taxonomy term is <c>facet:key</c>, so three facets share one field without
    /// a cuisine ever answering a course.
    /// </summary>
    internal static string IndexValue(string facet, string value) =>
        TaxonomyFacetOf.TryGetValue(facet, out var taxonomy) ? $"{taxonomy}:{value}" : value;
}

/// <summary>
/// The rating bands a search offers (CM-03, RP.3.7): four stars and up, three and up, two and up, as "4 stars and
/// up" reads. A recipe is in every band its average reaches, so one count tells a cook what each band would give.
/// </summary>
/// <remarks>
/// The average is Community's, rounded there once (two decimals), and a band is a floor: 3.95 is in "3 and up" and
/// not in "4 and up", because it is not four stars. A recipe nobody has rated is in <b>no</b> band: its average is
/// null, which is not nought and not good.
/// </remarks>
public static class SearchRatingFacet
{
    /// <summary>The floors, best first, as the panel shows them.</summary>
    public static IReadOnlyList<int> Bands { get; } = [4, 3, 2];

    /// <summary>Every band an average reaches, as the index holds them; none for a recipe with no rating.</summary>
    public static IEnumerable<string> BandsOf(decimal? average) => average is { } rating
        ? Bands.Where(band => rating >= band)
            .Select(band => band.ToString(System.Globalization.CultureInfo.InvariantCulture))
        : [];

    /// <summary>Its words: "4 stars and up". A band is a floor, so it is read as "and up".</summary>
    public static string Label(int band) =>
        $"{band.ToString(System.Globalization.CultureInfo.InvariantCulture)} stars and up";
}

/// <summary>
/// The time bands a search offers (RP.1.16): at most 15, 30, 45 or 60 minutes, as the mockup's pills read. A recipe
/// is in every band its total time is within, so one count tells a cook what each band would give.
/// </summary>
/// <remarks>
/// Total time is the sum of the parts the author entered, and is null when none was (PC-122). A recipe whose author
/// gave no time is in <b>no</b> band: it is not quick and not slow, it is unknown, and a cook who asks for "under 30
/// minutes" is not shown it.
/// </remarks>
public static class SearchTimeFacet
{
    public static IReadOnlyList<int> Bands { get; } = [15, 30, 45, 60];

    /// <summary>Every band a total time falls within, as the index holds them; none for a recipe with no time.</summary>
    public static IEnumerable<string> BandsOf(int? totalMinutes) => totalMinutes is { } minutes
        ? Bands.Where(band => minutes <= band).Select(band => band.ToString(System.Globalization.CultureInfo.InvariantCulture))
        : [];

    /// <summary>Its words: "Under 30 min". A band is a ceiling, so it is read as "under".</summary>
    public static string Label(int band) =>
        $"Under {band.ToString(System.Globalization.CultureInfo.InvariantCulture)} min";
}

/// <summary>
/// The diets a search offers, and the words for them (RP.1.16): RP.1.9's six tags, in its order. A recipe answers one
/// only when the tag in effect is <c>suitable</c> — never when it is not confirmed, which is not "suitable" (PC-149).
/// </summary>
/// <remarks>
/// The words are Search's own, as the bylines are (PC-181), rather than fifteen names on every recipe's message. They
/// are the catalogue's for each diet, and nothing here is advice: a diet is a label, not a claim about health.
/// Low-carb and high-protein wait on nutrition per serving (PC-150) and will count 0 until a moderator says otherwise.
/// </remarks>
public static class SearchDietFacet
{
    /// <summary>The state a diet tag must be in for a recipe to answer the facet.</summary>
    public const string Suitable = "suitable";

    public static IReadOnlyList<(string Key, string Label)> Values { get; } =
    [
        ("vegetarian", "Vegetarian"),
        ("vegan", "Vegan"),
        ("gluten-free", "Gluten-free"),
        ("dairy-free", "Dairy-free"),
        ("low-carb", "Low-carb"),
        ("high-protein", "High-protein"),
    ];

    public static IReadOnlyList<string> Keys { get; } = [.. Values.Select(value => value.Key)];
}

/// <summary>
/// The allergens a search can leave out, and the words for them (RP.1.16): the nine major food allergens, in the
/// catalogue's order and words, as RP.1.9 names them.
/// </summary>
/// <remarks>
/// A recipe answers one only when its flag in effect is <c>does-not-contain</c> — every ingredient known not to be
/// made from it. A recipe that is <b>not confirmed</b> is left out, which is the prompt's restriction and RP.1.9's
/// rule: not confirmed is never "free of". Cross-contact is not assessed, and this is not an allergen promise.
/// </remarks>
public static class SearchAllergenFacet
{
    /// <summary>The state an allergen flag must be in for a recipe to answer "leave this out".</summary>
    public const string DoesNotContain = "does-not-contain";

    public static IReadOnlyList<(string Key, string Label)> Values { get; } =
    [
        ("milk", "Milk"),
        ("eggs", "Eggs"),
        ("fish", "Fish"),
        ("crustacean-shellfish", "Crustacean shellfish"),
        ("tree-nuts", "Tree nuts"),
        ("peanuts", "Peanuts"),
        ("wheat", "Wheat"),
        ("soybeans", "Soybeans"),
        ("sesame", "Sesame"),
    ];

    public static IReadOnlyList<string> Keys { get; } = [.. Values.Select(value => value.Key)];
}

/// <summary>The difficulties a search offers: Recipes' three (PC-125), in its order.</summary>
public static class SearchDifficultyFacet
{
    public static IReadOnlyList<(string Key, string Label)> Values { get; } =
    [
        ("easy", "Easy"),
        ("medium", "Medium"),
        ("hard", "Hard"),
    ];

    public static IReadOnlyList<string> Keys { get; } = [.. Values.Select(value => value.Key)];
}

/// <summary>
/// The words a page puts above each facet (RP.1.16). Search's own, as the bylines and the facets' value words are:
/// one place, so the API answers words a page shows rather than keys a page has to translate.
/// </summary>
public static class FacetLabels
{
    public static string Of(string facet) => facet switch
    {
        SearchFacets.Time => "Total time",
        SearchFacets.Rating => "Rating",
        SearchFacets.Diet => "Diet",
        SearchFacets.Without => "Leave out allergens",
        SearchFacets.Cuisine => "Cuisine",
        SearchFacets.Course => "Course",
        SearchFacets.MainIngredient => "Main ingredient",
        SearchFacets.Occasion => "Occasion",
        SearchFacets.Equipment => "Equipment",
        SearchFacets.Difficulty => "Difficulty",
        _ => facet,
    };
}
