namespace PantryCooks.Catalog.Domain.Managers.Reference;

/// <summary>One locale's words for a term: its name, and where it has them, a plural and an abbreviation.</summary>
public sealed record TermLabel(string Name, string? Plural = null, string? Abbreviation = null);

/// <summary>A reference term: its stable key and its words in each locale the catalogue supports.</summary>
public sealed record ReferenceTerm(string Key, IReadOnlyDictionary<string, TermLabel> Labels)
{
    /// <summary>The words for <paramref name="locale"/>, or the default locale's when it has none of its own.</summary>
    public TermLabel LabelFor(string locale) =>
        Labels.TryGetValue(locale, out var label) ? label : Labels[CatalogVocabulary.DefaultLocale];
}

/// <summary>What a measurement unit measures.</summary>
public static class UnitDimensions
{
    public const string Mass = "mass";
    public const string Volume = "volume";
    public const string Count = "count";
}

/// <summary>Which measuring system a unit belongs to.</summary>
public static class UnitSystems
{
    public const string Us = "us";
    public const string Metric = "metric";

    /// <summary>A unit both systems use, such as "each".</summary>
    public const string Any = "any";
}

/// <summary>
/// A measurement unit: its dimension and, for mass and volume, how many grams or millilitres one of it is. The
/// amounts are exact definitions (the US customary units as defined in NIST Handbook 44), not measurements.
/// </summary>
public sealed record MeasurementUnitTerm(
    string Key, string Dimension, decimal? BaseAmount, string System, IReadOnlyDictionary<string, TermLabel> Labels)
{
    public TermLabel LabelFor(string locale) =>
        Labels.TryGetValue(locale, out var label) ? label : Labels[CatalogVocabulary.DefaultLocale];
}

/// <summary>
/// The catalogue's reference vocabularies (RP.0.9): aisles, the nine major food allergens, diets, measurement units and
/// nutrition sources, each with a stable key and words per locale. They are seeded into the <c>catalog</c> schema from
/// here, so an ingredient's aisle, allergen and density unit are foreign keys; the words are served from here until a
/// prompt makes the terms editable (RP.4.5).
/// </summary>
/// <remarks>
/// <para>
/// The allergen and diet keys are Identity's preference keys exactly (PC-41): <c>vegetarian</c> … <c>paleo</c>, and the
/// nine major food allergens of FD&amp;C Act §201(qq) — <c>milk</c> … <c>sesame</c>. A key is never renamed; adding one
/// is not a breaking change. <c>CatalogVocabularyTests</c> holds the two lists to PC-41's.
/// </para>
/// <para>
/// Locale-ready (NF-12): every word is keyed by locale, and <see cref="DefaultLocale"/> is the only one at launch. A
/// locale is supported once its words are here and it is named in <c>Catalog:Locales</c>.
/// </para>
/// </remarks>
public static class CatalogVocabulary
{
    public const string DefaultLocale = "en-US";

    /// <summary>The locales whose words the vocabularies carry.</summary>
    public static readonly IReadOnlyList<string> LocalesWithWords = [DefaultLocale];

    /// <summary>Where ingredients the catalogue cannot place go: never hidden (RP.5.4).</summary>
    public const string OtherAisle = "other";

    public static readonly IReadOnlyList<ReferenceTerm> Aisles =
    [
        DefineTerm("produce", "Produce"),
        DefineTerm("meat-seafood", "Meat and seafood"),
        DefineTerm("dairy-eggs", "Dairy and eggs"),
        DefineTerm("bakery", "Bakery"),
        DefineTerm("baking", "Baking"),
        DefineTerm("spices", "Spices and seasonings"),
        DefineTerm("oils-condiments", "Oils, vinegars and condiments"),
        DefineTerm("canned-jarred", "Canned and jarred"),
        DefineTerm("pasta-grains", "Pasta, rice and grains"),
        DefineTerm("nuts-seeds-dried-fruit", "Nuts, seeds and dried fruit"),
        DefineTerm("frozen", "Frozen"),
        DefineTerm("beverages", "Beverages"),
        DefineTerm(OtherAisle, "Other"),
    ];

    /// <summary>The nine major food allergens of FD&amp;C Act §201(qq) (FALCPA 2004; sesame by the FASTER Act 2021).</summary>
    public static readonly IReadOnlyList<ReferenceTerm> Allergens =
    [
        DefineTerm("milk", "Milk"),
        DefineTerm("eggs", "Eggs"),
        DefineTerm("fish", "Fish"),
        DefineTerm("crustacean-shellfish", "Crustacean shellfish"),
        DefineTerm("tree-nuts", "Tree nuts"),
        DefineTerm("peanuts", "Peanuts"),
        DefineTerm("wheat", "Wheat"),
        DefineTerm("soybeans", "Soybeans"),
        DefineTerm("sesame", "Sesame"),
    ];

    /// <summary>Diets are labels a person chooses, never advice (<c>.claude/rules/ai.md</c>).</summary>
    public static readonly IReadOnlyList<ReferenceTerm> Diets =
    [
        DefineTerm("vegetarian", "Vegetarian"),
        DefineTerm("vegan", "Vegan"),
        DefineTerm("pescatarian", "Pescatarian"),
        DefineTerm("gluten-free", "Gluten-free"),
        DefineTerm("dairy-free", "Dairy-free"),
        DefineTerm("low-carb", "Low-carb"),
        DefineTerm("keto", "Keto"),
        DefineTerm("paleo", "Paleo"),
    ];

    /// <summary>Where a nutrition link points. The nutrition prompt decides which is used; the links are kept now.</summary>
    public static readonly IReadOnlyList<ReferenceTerm> NutritionSources =
    [
        DefineTerm("usda-fdc", "USDA FoodData Central"),
    ];

    public static readonly IReadOnlyList<MeasurementUnitTerm> Units =
    [
        DefineUnit("g", UnitDimensions.Mass, 1m, UnitSystems.Metric, "gram", "grams", "g"),
        DefineUnit("kg", UnitDimensions.Mass, 1000m, UnitSystems.Metric, "kilogram", "kilograms", "kg"),
        DefineUnit("oz", UnitDimensions.Mass, 28.349523125m, UnitSystems.Us, "ounce", "ounces", "oz"),
        DefineUnit("lb", UnitDimensions.Mass, 453.59237m, UnitSystems.Us, "pound", "pounds", "lb"),
        DefineUnit("ml", UnitDimensions.Volume, 1m, UnitSystems.Metric, "milliliter", "milliliters", "ml"),
        DefineUnit("l", UnitDimensions.Volume, 1000m, UnitSystems.Metric, "liter", "liters", "l"),
        DefineUnit("tsp", UnitDimensions.Volume, 4.92892159375m, UnitSystems.Us, "teaspoon", "teaspoons", "tsp"),
        DefineUnit("tbsp", UnitDimensions.Volume, 14.78676478125m, UnitSystems.Us, "tablespoon", "tablespoons", "tbsp"),
        DefineUnit("fl-oz", UnitDimensions.Volume, 29.5735295625m, UnitSystems.Us, "fluid ounce", "fluid ounces", "fl oz"),
        DefineUnit("cup", UnitDimensions.Volume, 236.5882365m, UnitSystems.Us, "cup", "cups", "c"),
        DefineUnit("pint", UnitDimensions.Volume, 473.176473m, UnitSystems.Us, "pint", "pints", "pt"),
        DefineUnit("quart", UnitDimensions.Volume, 946.352946m, UnitSystems.Us, "quart", "quarts", "qt"),
        DefineUnit("gallon", UnitDimensions.Volume, 3785.411784m, UnitSystems.Us, "gallon", "gallons", "gal"),
        DefineUnit("each", UnitDimensions.Count, null, UnitSystems.Any, "each", "each", "ea"),
    ];

    public static ReferenceTerm? Aisle(string key) => Aisles.FirstOrDefault(term => term.Key == key);

    public static ReferenceTerm? Allergen(string key) => Allergens.FirstOrDefault(term => term.Key == key);

    public static ReferenceTerm? NutritionSource(string key) => NutritionSources.FirstOrDefault(term => term.Key == key);

    public static MeasurementUnitTerm? Unit(string key) => Units.FirstOrDefault(unit => unit.Key == key);

    private static ReferenceTerm DefineTerm(string key, string name) =>
        new(key, new Dictionary<string, TermLabel>(StringComparer.Ordinal) { [DefaultLocale] = new TermLabel(name) });

    private static MeasurementUnitTerm DefineUnit(
        string key, string dimension, decimal? baseAmount, string system, string name, string plural, string abbreviation) =>
        new(key, dimension, baseAmount, system,
            new Dictionary<string, TermLabel>(StringComparer.Ordinal) { [DefaultLocale] = new TermLabel(name, plural, abbreviation) });
}
