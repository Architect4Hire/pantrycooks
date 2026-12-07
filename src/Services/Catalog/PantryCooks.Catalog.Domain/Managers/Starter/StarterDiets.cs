using System.Text.Json;

namespace PantryCooks.Catalog.Domain.Managers.Starter;

/// <summary>One starter ingredient's diet answers, as <c>tools/catalog-starter/diets.mjs</c> writes them.</summary>
internal sealed record StarterDietEntry(string Key, IReadOnlyList<StarterDietAnswer> Diets);

internal sealed record StarterDietAnswer(string Diet, string Status);

/// <summary>
/// The starter catalogue's diet review (RP.1.9): vegetarian, vegan and gluten-free answers for the starter ingredients,
/// written for PantryCooks from what each food is made from and left unanswered wherever a brand or a process decides.
/// Embedded in this assembly and loaded once per <see cref="Version"/> onto every ingredient with that key that no
/// editor has answered for any diet yet. <c>tools/catalog-starter/README.md</c> says how it is made.
/// </summary>
internal sealed record StarterDiets(string Version, string Source, string Citation, IReadOnlyList<StarterDietEntry> Ingredients)
{
    public const string ResourceName = "PantryCooks.Catalog.StarterDiets.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<StarterDiets> Embedded = new(() =>
    {
        using var stream = typeof(StarterDiets).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The starter diet review ({ResourceName}) is not embedded.");
        return JsonSerializer.Deserialize<StarterDiets>(stream, Json)
            ?? throw new InvalidOperationException("The starter diet review is empty.");
    });

    public static StarterDiets Load() => Embedded.Value;
}
