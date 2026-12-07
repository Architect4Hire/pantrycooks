using PantryCooks.BuildingBlocks.Text;

namespace PantryCooks.BuildingBlocks.Tests.Text;

/// <summary>
/// The matching form every catalogue word is stored and compared in (RP.0.9's lookup rules), shared by Catalog's
/// lookup and Recipes' ingredient line parser (RP.1.8, PC-140) so the two can never disagree about what a word is.
/// </summary>
public class MatchingFormTests
{
    [Theory]
    [InlineData("Zucchini", "zucchini")]
    [InlineData("  Cherry   Tomatoes ", "cherry tomatoes")]
    [InlineData("jalapeño", "jalapeno")]
    [InlineData("JALAPEÑO", "jalapeno")]
    [InlineData("crème fraîche", "creme fraiche")]
    [InlineData("half-and-half", "half and half")]
    [InlineData("confectioners' sugar", "confectioners sugar")]
    [InlineData("confectioners’ sugar", "confectioners sugar")]
    [InlineData("Gruyère", "gruyere")]
    [InlineData("salt & pepper", "salt pepper")]
    [InlineData("!!!", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void A_word_is_compared_without_case_accents_or_punctuation(string? given, string expected) =>
        Assert.Equal(expected, MatchingForm.Normalize(given));

    [Theory]
    [InlineData("berries", "berry")]
    [InlineData("tomatoes", "tomato")]
    [InlineData("radishes", "radish")]
    [InlineData("peaches", "peach")]
    [InlineData("leaves", "leaf")]
    [InlineData("carrots", "carrot")]
    [InlineData("cherry tomatoes", "cherry tomato")]
    public void The_english_plural_rules_offer_the_singular(string plural, string singular) =>
        Assert.Contains(singular, MatchingForm.SingularCandidates(plural, "en-US"));

    [Fact]
    public void A_word_ending_in_a_double_s_is_not_a_plural() =>
        Assert.Empty(MatchingForm.SingularCandidates("glass", "en-US"));

    [Fact]
    public void The_plural_rules_are_english_only() =>
        Assert.Empty(MatchingForm.SingularCandidates("tomatoes", "fr-FR"));
}
