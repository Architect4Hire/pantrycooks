using System.Globalization;
using System.Text.RegularExpressions;
using PantryCooks.Recipes.Domain.Managers.Samples;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>One seed recipe's lines, as the scaling and conversion fixtures read them.</summary>
internal sealed record SeedRecipe(string Title, string Source, int? Servings, IReadOnlyList<string> Lines);

/// <summary>
/// The seed recipes (RP.2.1, RP.2.2): the page seed's three, read from the seed script itself so the fixtures follow
/// it (<c>tools/recipe-seed/recipes.mjs</c>, PC-163), and the six development samples (<see cref="SampleRecipes"/>).
/// </summary>
internal static partial class SeedRecipes
{
    public static List<SeedRecipe> All()
    {
        var recipes = new List<SeedRecipe>();
        var script = SourceTree.Read("tools/recipe-seed/recipes.mjs");

        foreach (var block in script.Split("request: {", StringSplitOptions.None).Skip(1))
        {
            var title = TitlePattern().Match(block).Groups["title"].Value;
            var servings = ServingsPattern().Match(block) is { Success: true } match
                ? int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture)
                : (int?)null;
            var lines = LinesPattern().Matches(block)
                .SelectMany(list => QuotedPattern().Matches(list.Groups["lines"].Value).Select(quoted => quoted.Groups["text"].Value))
                .ToList();

            recipes.Add(new SeedRecipe(title, "tools/recipe-seed/recipes.mjs", servings, lines));
        }

        foreach (var sample in SampleRecipes.All)
        {
            recipes.Add(new SeedRecipe(
                sample.Title,
                "SampleRecipes",
                sample.Create.Yield?.Servings,
                [.. (sample.Create.IngredientGroups ?? []).SelectMany(group => group!.Lines ?? []).Select(line => line!.Text!)]));
        }

        return recipes;
    }

    [GeneratedRegex(@"title: '(?<title>[^']+)'")]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"servings: (?<n>\d+)")]
    private static partial Regex ServingsPattern();

    [GeneratedRegex(@"lines: \[(?<lines>.*?)\]\.map", RegexOptions.Singleline)]
    private static partial Regex LinesPattern();

    [GeneratedRegex(@"'(?<text>[^']*)'")]
    private static partial Regex QuotedPattern();
}
