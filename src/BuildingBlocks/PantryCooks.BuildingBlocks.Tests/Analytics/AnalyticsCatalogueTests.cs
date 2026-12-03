using System.Reflection;
using PantryCooks.BuildingBlocks.Analytics;

namespace PantryCooks.BuildingBlocks.Tests.Analytics;

/// <summary>
/// The catalogue holds itself to what RP.0.11 allows an event to carry: no field can hold text, none reads as
/// sensitive, and every closed list really is closed. These fail on the catalogue, before any call site exists.
/// </summary>
public class AnalyticsCatalogueTests
{
    [Fact]
    public void Every_event_has_a_versioned_snake_case_name_recorded_once()
    {
        Assert.NotEmpty(AnalyticsCatalogue.All);
        Assert.Equal(
            AnalyticsCatalogue.All.Select(definition => definition.Name).Distinct().Count(),
            AnalyticsCatalogue.All.Count);

        Assert.All(AnalyticsCatalogue.All, definition =>
        {
            Assert.Matches("^[a-z][a-z_]*$", definition.Name);
            Assert.True(definition.Name.Length <= AnalyticsPolicy.EventNameMaxLength, definition.Name);
            Assert.True(definition.Version >= 1, definition.Name);
            Assert.False(string.IsNullOrWhiteSpace(definition.Recorded), $"{definition.Name} does not say when it is recorded.");
            Assert.NotEmpty(definition.Fields);
        });
    }

    /// <summary>
    /// The whole of RP.0.11's "no free text": the kinds are a closed set, and not one of them is a string a caller
    /// chooses. A new kind that could hold words fails here.
    /// </summary>
    [Fact]
    public void No_field_kind_can_hold_text()
    {
        Assert.Equal(
            [
                AnalyticsFieldKind.Id, AnalyticsFieldKind.Count, AnalyticsFieldKind.Duration,
                AnalyticsFieldKind.Flag, AnalyticsFieldKind.Choice, AnalyticsFieldKind.Token,
            ],
            Enum.GetValues<AnalyticsFieldKind>().Order());

        // The two kinds that take a string take only a value from the catalogue's own list, or a token this pattern
        // allows: no sentence, no punctuation, no newline, nothing over forty characters.
        Assert.All(
            ["a search term", "Nice with lemon!", "sam@example.com", "line\none", new string('x', 41), "Shellfish"],
            text => Assert.False(AnalyticsPolicy.IsToken(text), text));
    }

    /// <summary>
    /// Every field that carries a value of its own is held to the name rule. A <see cref="AnalyticsFieldKind.Flag"/>
    /// is exempt, and only a flag: one bit can carry nothing, so <c>hasText</c> says that a review had words and
    /// cannot say what they were.
    /// </summary>
    [Fact]
    public void No_field_reads_as_sensitive_or_as_something_someone_wrote()
    {
        var keys = AnalyticsCatalogue.All
            .SelectMany(definition => definition.Fields.Select(field => (definition.Name, field.Key, field.Kind)))
            .Where(entry => entry.Kind != AnalyticsFieldKind.Flag);

        Assert.All(keys, entry => Assert.False(
            AnalyticsCatalogue.IsSensitiveKey(entry.Key),
            $"{entry.Name}.{entry.Key} reads as sensitive or as content; no event may carry it."));

        // The exemption is a flag's alone, and the one field that uses it is a flag.
        Assert.Equal(AnalyticsFieldKind.Flag, AnalyticsCatalogue.Find(AnalyticsEventNames.ReviewSubmitted)!.Field("hasText")!.Kind);
        Assert.All(
            AnalyticsCatalogue.All.SelectMany(definition => definition.Fields)
                .Where(field => field.Kind != AnalyticsFieldKind.Flag && AnalyticsCatalogue.IsSensitiveKey(field.Key)),
            field => Assert.Fail($"{field.Key} is a {field.Kind}, which the name rule does not exempt."));
    }

    [Theory]
    [InlineData("searchQuery", true)]
    [InlineData("reviewText", true)]
    [InlineData("memberName", true)]
    [InlineData("diets", true)]
    [InlineData("allergenCount", true)]
    [InlineData("householdId", true)]
    [InlineData("ipAddress", true)]
    [InlineData("note", true)]
    [InlineData("termCount", false)]
    [InlineData("recipeId", false)]
    [InlineData("arrivedFrom", false)]
    [InlineData("lineCount", false)]
    [InlineData("durationSeconds", false)]
    public void The_sensitive_key_rule_reads_whole_words(string key, bool sensitive) =>
        Assert.Equal(sensitive, AnalyticsCatalogue.IsSensitiveKey(key));

    [Fact]
    public void Every_field_is_declared_once_per_event_in_lower_camel_case()
    {
        Assert.All(AnalyticsCatalogue.All, definition =>
        {
            Assert.Equal(
                definition.Fields.Select(field => field.Key).Distinct(StringComparer.Ordinal).Count(),
                definition.Fields.Count);
            Assert.All(definition.Fields, field => Assert.Matches("^[a-z][A-Za-z0-9]*$", field.Key));
        });
    }

    [Fact]
    public void A_choice_declares_its_values_and_nothing_else_does()
    {
        foreach (var definition in AnalyticsCatalogue.All)
        {
            foreach (var field in definition.Fields)
            {
                var at = $"{definition.Name}.{field.Key}";
                if (field.Kind == AnalyticsFieldKind.Choice)
                {
                    Assert.True(field.Values.Count >= 2, $"{at} is a choice with fewer than two values.");
                    Assert.All(field.Values, value => Assert.True(AnalyticsPolicy.IsToken(value), $"{at} offers {value}."));
                    Assert.Equal(field.Values.Distinct(StringComparer.Ordinal).Count(), field.Values.Count);
                }
                else
                {
                    Assert.Empty(field.Values);
                }
            }
        }
    }

    [Fact]
    public void Every_surface_is_one_of_the_shared_list()
    {
        var surfaces = AnalyticsCatalogue.All
            .SelectMany(definition => definition.Fields.Where(field => field.Key == "surface"))
            .ToList();

        Assert.NotEmpty(surfaces);
        Assert.All(surfaces, field => Assert.Equal(AnalyticsSurfaces.All, field.Values));
        Assert.Equal(AnalyticsSurfaces.All.Distinct(StringComparer.Ordinal).Count(), AnalyticsSurfaces.All.Count);
    }

    [Fact]
    public void Every_count_and_duration_is_bounded()
    {
        var bounded = AnalyticsCatalogue.All
            .SelectMany(definition => definition.Fields
                .Where(field => field.Kind is AnalyticsFieldKind.Count or AnalyticsFieldKind.Duration)
                .Select(field => (definition.Name, field)));

        Assert.All(bounded, entry => Assert.InRange(
            entry.field.Max,
            1,
            entry.field.Kind == AnalyticsFieldKind.Duration ? AnalyticsPolicy.MaxDurationSeconds : AnalyticsPolicy.DefaultMaxCount));
    }

    /// <summary>Every name a service records is a constant here, so a call site never spells one itself.</summary>
    [Fact]
    public void Every_event_has_a_constant_and_every_constant_an_event()
    {
        var constants = typeof(AnalyticsEventNames)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (string)field.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal);

        Assert.Equal(AnalyticsCatalogue.All.Select(definition => definition.Name).Order(StringComparer.Ordinal), constants);
    }

    /// <summary>The funnel NF-11 asks for: view, search, save, plan, list, cart, cook and review are all there.</summary>
    [Fact]
    public void The_funnel_is_complete()
    {
        Assert.All(
            [
                AnalyticsEventNames.RecipeViewed, AnalyticsEventNames.SearchPerformed, AnalyticsEventNames.RecipeSaved,
                AnalyticsEventNames.RecipePlanned, AnalyticsEventNames.ListLinesAdded, AnalyticsEventNames.CartHandedOff,
                AnalyticsEventNames.CookStarted, AnalyticsEventNames.CookCompleted, AnalyticsEventNames.ReviewSubmitted,
            ],
            name => Assert.NotNull(AnalyticsCatalogue.Find(name)));
    }

    /// <summary>A review's words are never recorded, only that there were some.</summary>
    [Fact]
    public void A_review_records_its_rating_and_whether_it_had_words()
    {
        var review = AnalyticsCatalogue.Find(AnalyticsEventNames.ReviewSubmitted)!;

        Assert.Equal(AnalyticsFieldKind.Count, review.Field("rating")!.Kind);
        Assert.Equal(AnalyticsPolicy.MaxRating, review.Field("rating")!.Max);
        Assert.Equal(AnalyticsFieldKind.Flag, review.Field("hasText")!.Kind);

        // Nothing in a review's event is a string at all: a rating, two flags and the recipe's id.
        Assert.DoesNotContain(review.Fields, field => field.Kind is AnalyticsFieldKind.Choice or AnalyticsFieldKind.Token);
    }

    [Fact]
    public void An_unknown_event_is_not_found() => Assert.Null(AnalyticsCatalogue.Find("recipe_eaten"));
}
