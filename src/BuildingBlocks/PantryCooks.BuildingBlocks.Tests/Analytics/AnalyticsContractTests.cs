using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Testing;

namespace PantryCooks.BuildingBlocks.Tests.Analytics;

/// <summary>
/// What the recorder refuses (RP.0.11): an event the catalogue does not declare, a field it does not declare for
/// that event, the wrong kind, a value outside what the field allows, and a missing required field. Each refusal
/// is a programming error at the call site, so it is thrown and nothing is recorded.
/// </summary>
public class AnalyticsContractTests
{
    private readonly AnalyticsCapture analytics = new();

    [Fact]
    public void An_event_the_catalogue_does_not_declare_is_refused()
    {
        var refused = Assert.Throws<AnalyticsContractException>(() => analytics.Record("recipe_eaten"));

        Assert.Contains("recipe_eaten", refused.Message, StringComparison.Ordinal);
        Assert.Empty(analytics.Recorded);
    }

    [Fact]
    public void A_field_the_event_does_not_declare_is_refused()
    {
        var refused = Assert.Throws<AnalyticsContractException>(() => analytics.Record(
            AnalyticsEventNames.SearchPerformed, fields => fields.Count("resultSize", 3)));

        Assert.Contains("resultSize", refused.Message, StringComparison.Ordinal);
        Assert.Contains("resultCount", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The nearest a call site can come to carrying words: the search's own query, offered to the only two fields
    /// that take a string. Both refuse it, and neither echoes it.
    /// </summary>
    [Theory]
    [InlineData("chicken thighs with lemon")]
    [InlineData("Peanut allergy — what can I make?")]
    public void Free_text_cannot_be_recorded(string typed)
    {
        var asChoice = Assert.Throws<AnalyticsContractException>(() => analytics.Record(
            AnalyticsEventNames.SearchPerformed, fields => fields.Choice("surface", typed)));
        var asToken = Assert.Throws<AnalyticsContractException>(() => analytics.Record(
            AnalyticsEventNames.ExperimentExposed, fields => fields.Token("experiment", typed)));

        Assert.All([asChoice, asToken], refused =>
        {
            Assert.DoesNotContain(typed, refused.Message, StringComparison.Ordinal);
            Assert.Contains($"a value of {typed.Length} characters", refused.Message, StringComparison.Ordinal);
        });
        Assert.Empty(analytics.Recorded);
    }

    [Fact]
    public void A_field_of_the_wrong_kind_is_refused()
    {
        Assert.Contains(
            "declared as Choice, not Count",
            Assert.Throws<AnalyticsContractException>(() => analytics.Record(
                AnalyticsEventNames.SearchPerformed, fields => fields.Count("surface", 1))).Message,
            StringComparison.Ordinal);

        Assert.Contains(
            "declared as Id, not Flag",
            Assert.Throws<AnalyticsContractException>(() => analytics.Record(
                AnalyticsEventNames.RecipeViewed, fields => fields.Flag("recipeId", true))).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_choice_the_field_does_not_offer_is_refused() =>
        Assert.Contains(
            "is not one of its declared values",
            Assert.Throws<AnalyticsContractException>(() => analytics.Record(
                AnalyticsEventNames.RecipePlanned, fields => fields
                    .Id("recipeId", Guid.NewGuid())
                    .Choice("slot", "brunch"))).Message,
            StringComparison.Ordinal);

    [Fact]
    public void A_count_or_duration_outside_the_field_is_refused()
    {
        Assert.Contains("outside 0..5", Assert.Throws<AnalyticsContractException>(() => analytics.Record(
            AnalyticsEventNames.ReviewSubmitted, fields => fields
                .Id("recipeId", Guid.NewGuid())
                .Count("rating", 6))).Message, StringComparison.Ordinal);

        Assert.Contains("outside 0..", Assert.Throws<AnalyticsContractException>(() => analytics.Record(
            AnalyticsEventNames.SearchPerformed, fields => fields
                .Choice("surface", AnalyticsSurfaces.RecipeSearch)
                .Count("termCount", -1)
                .Count("resultCount", 0))).Message, StringComparison.Ordinal);

        Assert.Contains("outside 0..", Assert.Throws<AnalyticsContractException>(() => analytics.Record(
            AnalyticsEventNames.CookCompleted, fields => fields
                .Id("recipeId", Guid.NewGuid())
                .Duration("durationSeconds", TimeSpan.FromDays(31)))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_required_field_that_was_not_set_is_refused() =>
        Assert.Contains(
            "requires surface, termCount, resultCount",
            Assert.Throws<AnalyticsContractException>(() => analytics.Record(AnalyticsEventNames.SearchPerformed)).Message,
            StringComparison.Ordinal);

    [Fact]
    public void A_field_set_twice_is_refused() =>
        Assert.Contains(
            "it was already set",
            Assert.Throws<AnalyticsContractException>(() => analytics.Record(
                AnalyticsEventNames.RecipeSaved, fields => fields
                    .Id("recipeId", Guid.NewGuid())
                    .Choice("action", "saved")
                    .Choice("action", "removed"))).Message,
            StringComparison.Ordinal);

    [Fact]
    public void The_fields_are_stored_in_the_catalogue_order_with_only_what_was_set()
    {
        var recipeId = Guid.NewGuid();

        analytics.Record(AnalyticsEventNames.SearchPerformed, fields => fields
            .Count("resultCount", 12)
            .Count("termCount", 2)
            .Choice("surface", AnalyticsSurfaces.RecipeSearch)
            .Flag("pantryOnly", true));
        analytics.Record(AnalyticsEventNames.RecipeViewed, fields => fields
            .Id("recipeId", recipeId)
            .Choice("surface", AnalyticsSurfaces.RecipePage));

        Assert.Equal(
            """{"surface":"recipe-search","termCount":2,"resultCount":12,"pantryOnly":true}""",
            analytics.Single(AnalyticsEventNames.SearchPerformed).Fields);
        Assert.Equal(
            $$"""{"recipeId":"{{recipeId:D}}","surface":"recipe-page"}""",
            analytics.Single(AnalyticsEventNames.RecipeViewed).Fields);
        Assert.Equal(1, analytics.Single(AnalyticsEventNames.RecipeViewed).Version);
    }

    [Fact]
    public void A_duration_is_stored_in_whole_seconds()
    {
        analytics.Record(AnalyticsEventNames.CookCompleted, fields => fields
            .Id("recipeId", Guid.NewGuid())
            .Duration("durationSeconds", TimeSpan.FromMinutes(42.5)));

        Assert.Contains("\"durationSeconds\":2550", analytics.Single(AnalyticsEventNames.CookCompleted).Fields, StringComparison.Ordinal);
    }
}
