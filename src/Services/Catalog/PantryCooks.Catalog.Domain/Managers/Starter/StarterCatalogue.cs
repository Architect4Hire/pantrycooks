using System.Text.Json;
using PantryCooks.Catalog.Domain.Managers.Ingredients;

namespace PantryCooks.Catalog.Domain.Managers.Starter;

/// <summary>One entry of the starter catalogue, as <c>tools/catalog-starter/generate.mjs</c> writes it.</summary>
internal sealed record StarterIngredient(
    string Key,
    string? Aisle,
    IReadOnlyList<IngredientTermViewModel?>? Names,
    IReadOnlyList<IngredientTermViewModel?>? Synonyms,
    DensityViewModel? Density,
    IReadOnlyList<StarterAllergen>? Allergens,
    IReadOnlyList<NutritionLinkViewModel?>? Nutrition)
{
    public IngredientInput ToInput() => new(
        Names, Synonyms, Aisle, Density,
        Allergens?.Select(flag => new AllergenFlagViewModel(flag.Key, flag.Status, flag.Source, flag.Citation)).ToList(),
        Nutrition);
}

internal sealed record StarterAllergen(string? Key, string? Status, string? Source, string? Citation);

/// <summary>
/// The starter catalogue (RP.0.9): about 350 ingredients a US kitchen reaches for most, written for PantryCooks, with
/// densities and nutrition links from USDA FoodData Central SR Legacy (public domain, CC0 1.0). Embedded in this
/// assembly and loaded once per <see cref="Version"/>: an entry is added only when no ingredient has its key or any of
/// its words, so an editor's work is never overwritten. <c>tools/catalog-starter/README.md</c> says how it is made.
/// </summary>
internal sealed record StarterCatalogue(string Version, string Locale, string Source, IReadOnlyList<StarterIngredient> Ingredients)
{
    public const string ResourceName = "PantryCooks.Catalog.StarterCatalogue.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<StarterCatalogue> Embedded = new(() =>
    {
        using var stream = typeof(StarterCatalogue).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The starter catalogue ({ResourceName}) is not embedded.");
        return JsonSerializer.Deserialize<StarterCatalogue>(stream, Json)
            ?? throw new InvalidOperationException("The starter catalogue is empty.");
    });

    public static StarterCatalogue Load() => Embedded.Value;
}
