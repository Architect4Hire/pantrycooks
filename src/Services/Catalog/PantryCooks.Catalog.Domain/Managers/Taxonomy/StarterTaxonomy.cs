using PantryCooks.Catalog.Contracts;

namespace PantryCooks.Catalog.Domain.Managers.Taxonomy;

/// <summary>One starter term: its facet, its key and its words in the default locale.</summary>
internal sealed record StarterTerm(string Facet, string Key, string Name);

/// <summary>
/// The starter taxonomy (RP.1.6, PC-128): the terms a US recipe library is browsed by, written for PantryCooks. Loaded
/// once per <see cref="Version"/> by the starter loader, beside the starter catalogue: a term is added only when its
/// facet has no term with its key, so an editor's work (RP.4.5) is never overwritten, and each one added publishes
/// <c>Catalog.TaxonomyTermChanged.v1</c> in the same transaction.
/// </summary>
/// <remarks>
/// <para>
/// No brand names, and nothing that makes a claim: a main ingredient is a label to browse by, never an allergen or a
/// diet; an occasion is a reason to cook, never advice.
/// </para>
/// <para>
/// A change to this list is a new <see cref="Version"/>. Loading it adds what is new and leaves every term already in
/// the catalogue alone — a renamed or retired term is RP.4.5's editors' to change, not a deploy's.
/// </para>
/// </remarks>
internal static class StarterTaxonomy
{
    /// <summary>Recorded in <c>catalog.StarterImports</c> beside the ingredient catalogue's own versions.</summary>
    public const string Version = "taxonomy-2026.12.1";

    public static IReadOnlyList<StarterTerm> Terms { get; } =
    [
        .. Facet(
            TaxonomyFacets.Cuisine,
            ("american", "American"),
            ("british", "British"),
            ("cajun-creole", "Cajun and Creole"),
            ("caribbean", "Caribbean"),
            ("chinese", "Chinese"),
            ("eastern-european", "Eastern European"),
            ("filipino", "Filipino"),
            ("french", "French"),
            ("german", "German"),
            ("greek", "Greek"),
            ("indian", "Indian"),
            ("irish", "Irish"),
            ("italian", "Italian"),
            ("japanese", "Japanese"),
            ("korean", "Korean"),
            ("latin-american", "Latin American"),
            ("mediterranean", "Mediterranean"),
            ("mexican", "Mexican"),
            ("middle-eastern", "Middle Eastern"),
            ("north-african", "North African"),
            ("southern", "Southern"),
            ("spanish", "Spanish"),
            ("thai", "Thai"),
            ("vietnamese", "Vietnamese")),
        .. Facet(
            TaxonomyFacets.Course,
            ("appetizer", "Appetizer"),
            ("soup", "Soup"),
            ("salad", "Salad"),
            ("main-dish", "Main dish"),
            ("side-dish", "Side dish"),
            ("bread", "Bread"),
            ("dessert", "Dessert"),
            ("drink", "Drink"),
            ("sauce-condiment", "Sauce or condiment")),
        .. Facet(
            TaxonomyFacets.MealType,
            ("breakfast", "Breakfast"),
            ("brunch", "Brunch"),
            ("lunch", "Lunch"),
            ("dinner", "Dinner"),
            ("snack", "Snack")),
        .. Facet(
            TaxonomyFacets.Occasion,
            ("weeknight", "Weeknight"),
            ("meal-prep", "Meal prep"),
            ("entertaining", "Entertaining"),
            ("potluck", "Potluck"),
            ("picnic", "Picnic"),
            ("game-day", "Game day"),
            ("birthday", "Birthday"),
            ("date-night", "Date night"),
            ("christmas", "Christmas"),
            ("thanksgiving", "Thanksgiving"),
            ("easter", "Easter"),
            ("hanukkah", "Hanukkah"),
            ("passover", "Passover"),
            ("lunar-new-year", "Lunar New Year"),
            ("ramadan", "Ramadan"),
            ("diwali", "Diwali"),
            ("fourth-of-july", "Fourth of July"),
            ("halloween", "Halloween")),
        .. Facet(
            TaxonomyFacets.Season,
            ("spring", "Spring"),
            ("summer", "Summer"),
            ("fall", "Fall"),
            ("winter", "Winter")),
        .. Facet(
            TaxonomyFacets.MainIngredient,
            ("chicken", "Chicken"),
            ("turkey", "Turkey"),
            ("beef", "Beef"),
            ("pork", "Pork"),
            ("lamb", "Lamb"),
            ("fish", "Fish"),
            ("shellfish", "Shellfish"),
            ("eggs", "Eggs"),
            ("tofu-tempeh", "Tofu and tempeh"),
            ("beans-legumes", "Beans and legumes"),
            ("pasta", "Pasta"),
            ("rice", "Rice"),
            ("grains", "Grains"),
            ("potatoes", "Potatoes"),
            ("vegetables", "Vegetables"),
            ("mushrooms", "Mushrooms"),
            ("cheese", "Cheese"),
            ("fruit", "Fruit"),
            ("chocolate", "Chocolate")),
        .. Facet(
            TaxonomyFacets.Technique,
            ("baking", "Baking"),
            ("roasting", "Roasting"),
            ("grilling", "Grilling"),
            ("broiling", "Broiling"),
            ("pan-frying", "Pan-frying"),
            ("deep-frying", "Deep-frying"),
            ("air-frying", "Air-frying"),
            ("sauteing", "Sautéing"),
            ("stir-frying", "Stir-frying"),
            ("braising", "Braising"),
            ("stewing", "Stewing"),
            ("slow-cooking", "Slow cooking"),
            ("pressure-cooking", "Pressure cooking"),
            ("steaming", "Steaming"),
            ("poaching", "Poaching"),
            ("smoking", "Smoking"),
            ("no-cook", "No-cook")),
        .. Facet(
            TaxonomyFacets.Equipment,
            ("slow-cooker", "Slow cooker"),
            ("pressure-cooker", "Pressure cooker"),
            ("air-fryer", "Air fryer"),
            ("dutch-oven", "Dutch oven"),
            ("cast-iron-skillet", "Cast-iron skillet"),
            ("sheet-pan", "Sheet pan"),
            ("stand-mixer", "Stand mixer"),
            ("food-processor", "Food processor"),
            ("blender", "Blender"),
            ("grill", "Grill"),
            ("wok", "Wok"),
            ("baking-dish", "Baking dish"),
            ("loaf-pan", "Loaf pan"),
            ("muffin-tin", "Muffin tin"),
            ("springform-pan", "Springform pan"),
            ("sous-vide-circulator", "Sous vide circulator")),
    ];

    private static IEnumerable<StarterTerm> Facet(string facet, params (string Key, string Name)[] terms) =>
        terms.Select(term => new StarterTerm(facet, term.Key, term.Name));
}
