using System.Text.Json;
using System.Text.Json.Nodes;
using PantryCooks.Household.Domain.Managers.ShoppingLists;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// How a list reads (SL-02, RP.5.3, PC-421), held to <c>Fixtures/shopping-list-merge.json</c>: every case's lines, and the
/// items, entries and totals the list must say. The merge is deterministic code, so a fixture is the whole of its truth.
/// </summary>
public sealed class ShoppingListMergeTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    public static TheoryData<string> Cases() => [.. Fixture()["cases"]!.AsArray().Select(node => (string)node!["name"]!)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_case_reads_as_the_fixture_says(string name)
    {
        var fixture = Fixture()["cases"]!.AsArray().Single(node => (string)node!["name"]! == name)!;
        var lines = fixture["lines"]!.AsArray().Select((node, index) => Line(node!, index)).ToList();

        var items = ShoppingListMerge.Items(lines);

        var expected = fixture["items"]!.AsArray().Select(item => (
            (string)item!["name"]!,
            string.Join(" | ", item["entries"]!.AsArray().Select(entry => Say(
                (string?)entry!["amount"], (string?)entry["words"], (bool?)entry["about"] ?? false,
                (bool?)entry["checked"] ?? false, (int)entry["from"]!))))).ToList();
        var actual = items.Select(item => (
            item.Name,
            string.Join(" | ", item.Entries.Select(entry => Say(entry.Amount, entry.Words, entry.About, entry.Checked, entry.From.Count))))).ToList();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Every_line_is_in_exactly_one_entry_so_none_is_lost()
    {
        foreach (var fixture in Fixture()["cases"]!.AsArray())
        {
            var lines = fixture!["lines"]!.AsArray().Select((node, index) => Line(node!, index)).ToList();
            var from = ShoppingListMerge.Items(lines).SelectMany(item => item.Entries).SelectMany(entry => entry.From).ToList();

            Assert.Equal(lines.Select(line => line.Id).Order(), from.Select(source => source.LineId).Order());
            Assert.All(from, source => Assert.Equal(lines.Single(line => line.Id == source.LineId).Amount, source.Amount));
        }
    }

    [Fact]
    public void Keys_are_unique_in_a_read_and_the_same_on_the_next()
    {
        var lines = Fixture()["cases"]!.AsArray()
            .SelectMany(fixture => fixture!["lines"]!.AsArray())
            .Select((node, index) => Line(node!, index))
            .ToList();

        var first = ShoppingListMerge.Items(lines);
        var keys = first.Select(item => item.Key).Concat(first.SelectMany(item => item.Entries).Select(entry => entry.Key)).ToList();

        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(ShoppingListMerge.Items(lines)));
    }

    [Fact]
    public void Amounts_too_large_to_add_exactly_are_each_said_as_they_were()
    {
        var huge = Enumerable.Range(0, 3)
            .Select(index => Line(JsonNode.Parse($$"""
                { "key": "milk", "name": "Milk", "amount": "a lot", "n": 999999937, "d": {{999999929 - index}}, "unit": "gallon" }
                """)!, index))
            .ToList();

        var entries = Assert.Single(ShoppingListMerge.Items(huge)).Entries;

        Assert.Equal(3, entries.Count);
        Assert.All(entries, entry => Assert.Equal(("a lot", 1), (entry.Amount, entry.From.Count)));
    }

    private static string Say(string? amount, string? words, bool about, bool isChecked, int from) =>
        $"{(isChecked ? "[x] " : string.Empty)}{(about ? "about " : string.Empty)}{amount ?? words ?? "-"} ({from})";

    private static ShoppingListLine Line(JsonNode node, int index)
    {
        var amount = (string?)node["amount"];
        var label = (string?)node["label"] ?? (string?)node["name"] ?? amount ?? string.Empty;
        var hasHigh = node["hn"] is not null;

        return new ShoppingListLine
        {
            Id = Guid.CreateVersion7(Start.AddSeconds(index)),
            HouseholdId = Guid.Empty,
            ListId = Guid.Empty,
            Label = label,
            Amount = amount,
            QuantityKind = node["n"] is null ? null : hasHigh ? "range" : "amount",
            Numerator = (long?)node["n"],
            Denominator = node["n"] is null ? null : (long?)node["d"] ?? 1,
            HighNumerator = (long?)node["hn"],
            HighDenominator = hasHigh ? (long?)node["hd"] ?? 1 : null,
            Unit = (string?)node["unit"],
            IngredientKey = (string?)node["key"],
            IngredientName = (string?)node["name"],
            PlainCount = (bool?)node["plain"] ?? false,
            CountWord = (string?)node["word"],
            RecipeId = Guid.Parse("0193a6c0-0000-7000-8000-00000000f001"),
            RecipeTitle = "Pancakes",
            RecipeSlug = "pancakes",
            AddedAt = Start.AddSeconds(index),
            CheckedAt = (bool?)node["checked"] == true ? Start.AddHours(1) : null,
        };
    }

    private static JsonNode Fixture()
    {
        using var stream = typeof(ShoppingListMergeTests).Assembly.GetManifestResourceStream("shopping-list-merge.json")
            ?? throw new InvalidOperationException("The merge fixtures are not embedded in the test assembly.");
        return JsonNode.Parse(stream)!;
    }
}
