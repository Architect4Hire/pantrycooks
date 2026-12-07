using System.Globalization;
using System.Text.Json.Nodes;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Parsing;

/// <summary>
/// The ingredient line parser against 508 real lines (RP.1.8's verification): every ingredient line of the 54
/// recipes in NHLBI's Heart-Healthy Eating collection, a US Government work in the public domain, copied verbatim
/// into <c>Fixtures/nhlbi-ingredient-lines.json</c> and matched against PantryCooks' own starter catalogue.
/// </summary>
/// <remarks>
/// <para>
/// Each line carries what a person choosing from the catalogue would record. Two things are held:
/// </para>
/// <list type="bullet">
/// <item><b>No confident line is wrong.</b> A line the parser scores at or above the threshold is used without a
/// person — on a public page, and later in a pantry match — so its amount, unit, ingredient and optional flag must
/// be exactly the person's. One that is not fails the test: a confident wrong parse is a defect, while a line sent to
/// a person is only a missed chance.</item>
/// <item><b>The grammar reads every line's amount and unit</b>, whatever becomes of the ingredient, because a line
/// sent to a person should arrive with its figures already right.</item>
/// </list>
/// <para>
/// And it reports the share parsed without help — confident and right — which may not fall below the floor. The
/// grammar was written with these lines in view (PC-146), so the share is what this collection gets, not a promise
/// for every recipe; a second collection read cold is the honest measure, and is RP.1.8's recorded gap.
/// </para>
/// </remarks>
public sealed class FixtureTests
{
    /// <summary>The share of lines parsed without help below which the parser has regressed. 2026.12.1 reads 76.6%.</summary>
    private const double Floor = 0.75;

    private static readonly Lazy<(JsonArray Lines, StarterCatalogue Catalogue)> Loaded = new(() =>
    (
        JsonNode.Parse(SourceTree.Read(
            "src/Services/Recipes/PantryCooks.Recipes.Tests/Parsing/Fixtures/nhlbi-ingredient-lines.json"))!["lines"]!.AsArray(),
        StarterCatalogue.Load()
    ));

    [Fact]
    public void The_fixture_holds_at_least_300_real_lines_each_with_a_person_s_answer()
    {
        var lines = Loaded.Value.Lines;

        Assert.True(lines.Count >= 300, $"{lines.Count} lines");
        Assert.All(lines, line => Assert.False(string.IsNullOrWhiteSpace(line!["text"]!.GetValue<string>())));

        // Every expected ingredient is a key the starter catalogue has, so no expectation names a phantom.
        var keys = Loaded.Value.Catalogue.Keys.Values.ToHashSet(StringComparer.Ordinal);
        Assert.All(
            lines.Select(line => line!["ingredient"]?.GetValue<string>()).OfType<string>(),
            key => Assert.Contains(key, keys));
    }

    [Fact]
    public void No_line_the_parser_is_sure_of_is_wrong_and_the_share_parsed_without_help_holds()
    {
        var (lines, catalogue) = Loaded.Value;
        var wrong = new List<string>();
        var confidentAndRight = 0;

        foreach (var line in lines)
        {
            var text = line!["text"]!.GetValue<string>();
            var parse = IngredientLineParser.Complete(IngredientLineGrammar.Read(text), catalogue.Hits);

            var amount = parse.Quantity?.ToDisplay();
            var ingredient = parse.IngredientId is { } id ? catalogue.Keys[id] : null;

            // The figures, for every line.
            if (amount != line["quantity"]?.GetValue<string>() || parse.UnitKey != line["unit"]?.GetValue<string>()
                || parse.UnitText != line["unitText"]?.GetValue<string>())
            {
                wrong.Add($"amount  {text} → {amount} {parse.UnitKey}/{parse.UnitText}");
            }

            if (parse.Status != ParseStatuses.Parsed)
            {
                continue;
            }

            // The ingredient and the optional flag, for every line used without a person.
            if (ingredient != line["ingredient"]?.GetValue<string>() || parse.Optional != line["optional"]!.GetValue<bool>())
            {
                wrong.Add($"sure    {text} → {ingredient} (confidence {parse.Confidence})");
                continue;
            }

            confidentAndRight++;
        }

        var share = (double)confidentAndRight / lines.Count;
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Parsed without help: {confidentAndRight} of {lines.Count} real lines ({share:P1}); the rest go to a person."));

        Assert.Empty(wrong);
        Assert.True(share >= Floor, string.Create(CultureInfo.InvariantCulture, $"{share:P1} parsed without help, below {Floor:P0}"));
    }
}
