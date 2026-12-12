using PantryCooks.Recipes.Domain.Managers.Scaling;

namespace PantryCooks.Recipes.Tests.Scaling;

/// <summary>
/// The rounding table, band by band and at each edge (RP.2.1, PC-227). Each case is an exact scaled amount in the
/// author's unit and what a cook is shown.
/// </summary>
public sealed class KitchenRoundingTests
{
    private static string Shown(string? unit, long numerator, long denominator = 1, long? highNumerator = null, long highDenominator = 1)
    {
        var rounded = KitchenRounding.Round(
            unit,
            Exact.Of(numerator, denominator),
            highNumerator is { } high ? Exact.Of(high, highDenominator) : null);

        var figure = rounded.High is { } top ? $"{rounded.Low}–{top}" : rounded.Low.ToString();
        var notes = (rounded.Smallest ? " smallest" : string.Empty) + (rounded.About ? " about" : string.Empty);
        return $"{figure} {(rounded.UnitKey is null or "each" ? "count" : rounded.UnitKey)}{notes}";
    }

    [Theory]
    // Under 1 tsp: eighths, never below one.
    [InlineData("tsp", 1, 16, "1/8 tsp smallest")]
    [InlineData("tsp", 1, 8, "1/8 tsp")]
    [InlineData("tsp", 3, 16, "1/4 tsp about")] // halfway goes up
    [InlineData("tsp", 7, 8, "7/8 tsp")]
    // 1 tsp to under 1 tbsp: quarters; 3 tsp is 1 tbsp.
    [InlineData("tsp", 9, 8, "5/4 tsp about")]
    [InlineData("tsp", 11, 4, "11/4 tsp")]
    [InlineData("tsp", 23, 8, "1/1 tbsp")]
    // 1 tbsp to under ¼ cup: halves; 4 tbsp is ¼ cup.
    [InlineData("tbsp", 9, 4, "5/2 tbsp about")]
    [InlineData("tbsp", 3, 1, "3/1 tbsp")]
    [InlineData("tbsp", 31, 8, "1/4 cup")]
    // ¼ to ½ cup: a cup measure only within 5%, otherwise tablespoons.
    [InlineData("cup", 1, 3, "1/3 cup")]
    [InlineData("tbsp", 5, 1, "5/1 tbsp")] // 5/16 cup: ⅓ is 6.7% off
    [InlineData("tbsp", 6, 1, "6/1 tbsp")] // 3/8 cup: ⅓ is 11% off
    [InlineData("tbsp", 7, 1, "7/1 tbsp")]
    // ½ cup and up: cup measures; below 1 cup, tablespoons when no cup is within 10%.
    [InlineData("tbsp", 8, 1, "1/2 cup")]
    [InlineData("tbsp", 9, 1, "9/1 tbsp")] // 9/16 cup: ½ is 11% off, ⅔ 18%
    [InlineData("cup", 5, 8, "2/3 cup")]
    [InlineData("cup", 7, 8, "14/1 tbsp")] // halfway between ¾ and 1 cup goes to 1, 14% off: tablespoons instead
    [InlineData("cup", 9, 8, "5/4 cup about")]
    [InlineData("cup", 3, 1, "3/1 cup")]
    [InlineData("cup", 40, 1, "40/1 cup")] // never on to quarts
    public void US_volume_rounds_in_teaspoons_tablespoons_and_cups(string unit, long numerator, long denominator, string shown) =>
        Assert.Equal(shown, Shown(unit, numerator, denominator));

    [Theory]
    [InlineData("quart", 3, 2, "3/2 quart")] // kept while at least one
    [InlineData("quart", 1, 4, "1/1 cup")] // below one, down the ladder
    [InlineData("pint", 5, 1, "5/1 pint")]
    [InlineData("gallon", 1, 2, "8/1 cup")]
    [InlineData("fl-oz", 5, 2, "5/2 fl-oz")]
    [InlineData("fl-oz", 1, 2, "1/1 tbsp")]
    public void Fluid_ounces_pints_quarts_and_gallons_are_kept_while_there_is_at_least_one(string unit, long numerator, long denominator, string shown) =>
        Assert.Equal(shown, Shown(unit, numerator, denominator));

    [Theory]
    [InlineData("oz", 1, 16, "1/4 oz smallest")]
    [InlineData("oz", 5, 4, "5/4 oz")]
    [InlineData("oz", 15, 4, "4/1 oz")] // from 2 oz, halves
    [InlineData("oz", 63, 4, "1/1 lb")] // 16 oz is 1 lb
    [InlineData("lb", 3, 8, "6/1 oz")] // a pound scaled down is ounces
    [InlineData("lb", 9, 2, "9/2 lb")]
    [InlineData("lb", 9, 8, "5/4 lb about")]
    public void US_weight_rounds_in_ounces_and_pounds(string unit, long numerator, long denominator, string shown) =>
        Assert.Equal(shown, Shown(unit, numerator, denominator));

    [Theory]
    [InlineData("g", 1, 2, "1/1 g smallest")]
    [InlineData("g", 15, 2, "8/1 g")]
    [InlineData("g", 125, 4, "30/1 g")] // 10–99: fives
    [InlineData("g", 125, 1, "125/1 g")] // 100–499: fives (kitchen-v2; v1 made it 130 g)
    [InlineData("g", 1131, 4, "285/1 g")] // 282.75 g
    [InlineData("g", 1010, 2, "510/1 g")] // 500–999: tens, halfway up
    [InlineData("g", 1800, 1, "9/5 kg")]
    [InlineData("kg", 1, 4, "250/1 g")]
    [InlineData("kg", 1, 1, "1/1 kg")]
    [InlineData("ml", 250, 6, "40/1 ml")]
    [InlineData("ml", 995, 1, "1/1 l")]
    [InlineData("l", 9, 8, "23/20 l")]
    public void Metric_rounds_in_grams_and_millilitres_then_kilograms_and_litres(string unit, long numerator, long denominator, string shown) =>
        Assert.Equal(shown, Shown(unit, numerator, denominator));

    [Theory]
    [InlineData(1, 3, "1/2 count smallest")] // never "0.33 eggs"
    [InlineData(3, 4, "1/1 count about")]
    [InlineData(3, 2, "3/2 count")]
    [InlineData(9, 4, "5/2 count about")]
    [InlineData(9, 2, "5/1 count about")] // from 3, whole
    [InlineData(24, 1, "24/1 count")]
    public void Counts_are_halves_under_three_and_whole_from_three(long numerator, long denominator, string shown)
    {
        Assert.Equal(shown, Shown(null, numerator, denominator));
        Assert.Equal(shown, Shown("each", numerator, denominator));
    }

    [Fact]
    public void A_range_takes_its_low_end_s_unit_and_two_ends_that_round_alike_are_one_amount()
    {
        // 2–3 tsp stays teaspoons rather than becoming ½–1 tbsp.
        Assert.Equal("2/1–3/1 tsp", Shown("tsp", 2, 1, 3, 1));
        Assert.Equal("6/1–9/1 tbsp", Shown("tbsp", 6, 1, 9, 1));
        Assert.Equal("22/1–26/1 count", Shown(null, 22, 1, 26, 1));

        // 1/16 to 1/10 of a teaspoon both round to the smallest step: one amount.
        Assert.Equal("1/8 tsp smallest", Shown("tsp", 1, 16, 1, 10));

        // Two ends that round alike are named as one amount is: 3 tsp is 1 tbsp, 16 oz is 1 lb.
        Assert.Equal("1/1 tbsp", Shown("tsp", 23, 8, 3, 1));
        Assert.Equal("1/1 lb", Shown("oz", 127, 8, 16, 1));
    }

    [Fact]
    public void The_table_has_a_version_a_change_to_it_must_move()
    {
        Assert.Equal("kitchen-v2", KitchenRounding.Version);
        Assert.Equal(0.10m, KitchenRounding.AboutBeyond);
        Assert.Equal(0.05m, KitchenRounding.CupWithin);
    }
}
