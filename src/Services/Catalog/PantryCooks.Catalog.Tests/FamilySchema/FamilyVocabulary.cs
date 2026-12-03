using System.Globalization;
using System.Text.Json.Nodes;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Tests.FamilySchema;

/// <summary>
/// <c>vocabulary.json</c> as the catalogue's own vocabulary (<see cref="CatalogVocabulary"/>) makes it: every unit,
/// allergen, diet and aisle key, in the catalogue's order, with its words in every locale the vocabulary has words
/// for. The shared file is held to this, so the keys another product writes are the keys Catalog seeds (PC-69).
/// </summary>
internal static class FamilyVocabulary
{
    public static JsonObject From(string documentVersion) => new()
    {
        ["schemaVersion"] = documentVersion,
        ["locales"] = new JsonArray([.. CatalogVocabulary.LocalesWithWords.Select(locale => JsonValue.Create(locale))]),
        ["units"] = new JsonArray([.. CatalogVocabulary.Units.Select(Unit)]),
        ["allergens"] = Terms(CatalogVocabulary.Allergens),
        ["diets"] = Terms(CatalogVocabulary.Diets),
        ["aisles"] = Terms(CatalogVocabulary.Aisles),
    };

    private static JsonObject Unit(MeasurementUnitTerm unit)
    {
        var node = new JsonObject
        {
            ["key"] = unit.Key,
            ["dimension"] = unit.Dimension,
            ["system"] = unit.System,
        };

        if (unit.BaseAmount is { } amount)
        {
            // An exact decimal as text, so nothing is lost to a reader's floating point.
            node["baseAmount"] = amount.ToString("0.############################", CultureInfo.InvariantCulture);
        }

        node["labels"] = new JsonArray([.. unit.Labels.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => (JsonNode)new JsonObject
        {
            ["locale"] = pair.Key,
            ["name"] = pair.Value.Name,
            ["plural"] = pair.Value.Plural,
            ["abbreviation"] = pair.Value.Abbreviation,
        })]);

        return node;
    }

    private static JsonArray Terms(IEnumerable<ReferenceTerm> terms) =>
        new([.. terms.Select(term => (JsonNode)new JsonObject
        {
            ["key"] = term.Key,
            ["labels"] = new JsonArray([.. term.Labels.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => (JsonNode)new JsonObject
            {
                ["locale"] = pair.Key,
                ["name"] = pair.Value.Name,
            })]),
        })]);
}
