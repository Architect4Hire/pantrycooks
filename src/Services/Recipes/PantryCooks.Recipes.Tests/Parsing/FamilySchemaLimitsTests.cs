using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Parsing;

/// <summary>
/// The parse's columns and the parser's units are the family schema's (PF-04, PC-142): every line PantryCooks keeps
/// makes a valid <c>urn:pantrycooks:schema:v1:recipe</c> ingredient line. Read from the schema files themselves, so a
/// change on either side fails here.
/// </summary>
public sealed class FamilySchemaLimitsTests
{
    private static JsonNode Schema(string file) => JsonNode.Parse(SourceTree.Read(
        $"src/Services/Catalog/PantryCooks.Catalog.Schema.Contracts/schemas/v1/{file}"))!;

    [Fact]
    public void The_parse_s_limits_are_the_family_schema_s_ingredient_line()
    {
        var schema = Schema("recipe.schema.json");
        var definitions = schema["$defs"]!;
        var line = definitions["ingredientLine"]!["properties"]!;

        Assert.Equal(RecipeParseLengths.UnitText, line["unitText"]!["maxLength"]!.GetValue<int>());
        Assert.Equal(RecipeParseLengths.Item, definitions["shortText"]!["maxLength"]!.GetValue<int>());
        Assert.Equal(RecipeParseLengths.Preparation, definitions["shortText"]!["maxLength"]!.GetValue<int>());
        Assert.Equal(RecipeParseLengths.UnitKey, definitions["key"]!["maxLength"]!.GetValue<int>());

        var rational = definitions["rational"]!["properties"]!;
        Assert.Equal(Rational.MaxTerm, rational["numerator"]!["maximum"]!.GetValue<long>());
        Assert.Equal(Rational.MaxTerm, rational["denominator"]!["maximum"]!.GetValue<long>());
        Assert.Equal(1, rational["numerator"]!["minimum"]!.GetValue<long>());

        // The three kinds a line's quantity may be, and the batch's two.
        Assert.Equal(
            QuantityKinds.All,
            definitions["quantity"]!["oneOf"]!.AsArray().Select(kind => kind!["properties"]!["kind"]!["const"]!.GetValue<string>()));
        Assert.Equal(
            [QuantityKinds.Amount, QuantityKinds.Range],
            definitions["measuredQuantity"]!["oneOf"]!.AsArray().Select(kind => kind!["properties"]!["kind"]!["const"]!.GetValue<string>()));

        Assert.Equal(
            RecipeParseLengths.UnitText,
            schema["properties"]!["yield"]!["properties"]!["batch"]!["properties"]!["unitText"]!["maxLength"]!.GetValue<int>());
    }

    [Fact]
    public void The_parser_s_unit_keys_are_exactly_the_shared_vocabulary_s()
    {
        var vocabulary = Schema("vocabulary.json")["units"]!.AsArray().Select(unit => unit!["key"]!.GetValue<string>());

        Assert.Equal(vocabulary.Order(StringComparer.Ordinal), IngredientUnits.Keys.Order(StringComparer.Ordinal));
    }
}
