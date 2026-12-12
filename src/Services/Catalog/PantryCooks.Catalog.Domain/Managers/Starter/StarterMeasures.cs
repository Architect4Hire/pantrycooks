using System.Text.Json;

namespace PantryCooks.Catalog.Domain.Managers.Starter;

/// <summary>One starter ingredient's measure answer, as <c>tools/catalog-starter/measures.mjs</c> writes it.</summary>
internal sealed record StarterMeasureEntry(string Key, string Measure);

/// <summary>
/// The starter catalogue's measure review (RP.2.2, PC-235): how a recipe measures each starter ingredient — weighed,
/// by volume or poured — and which are deliberately left unanswered (meat, fish, produce, cheese, bread, spices), which
/// are listed nowhere here. Embedded in this assembly and loaded once per <see cref="Version"/> onto every ingredient
/// with that key that no editor has answered yet. <c>tools/catalog-starter/README.md</c> says how it is made.
/// </summary>
internal sealed record StarterMeasures(string Version, string Citation, IReadOnlyList<StarterMeasureEntry> Ingredients)
{
    public const string ResourceName = "PantryCooks.Catalog.StarterMeasures.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<StarterMeasures> Embedded = new(() =>
    {
        using var stream = typeof(StarterMeasures).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The starter measure review ({ResourceName}) is not embedded.");
        return JsonSerializer.Deserialize<StarterMeasures>(stream, Json)
            ?? throw new InvalidOperationException("The starter measure review is empty.");
    });

    public static StarterMeasures Load() => Embedded.Value;
}
