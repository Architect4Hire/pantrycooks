using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Recipes.Domain.Managers.Parsing;

namespace PantryCooks.Recipes.Tests.Parsing;

/// <summary>The exact amount every quantity is kept in (RP.1.8, PC-142): the family schema's rational, in lowest terms.</summary>
public sealed class RationalTests
{
    [Theory]
    [InlineData(2, 4, 1, 2)]
    [InlineData(6, 3, 2, 1)]
    [InlineData(3, 2, 3, 2)]
    [InlineData(1_000_000_000, 1_000_000_000, 1, 1)]
    public void An_amount_is_kept_in_lowest_terms(long numerator, long denominator, long expectedNumerator, long expectedDenominator)
    {
        var value = Rational.Of(numerator, denominator)!.Value;

        Assert.Equal(expectedNumerator, value.Numerator);
        Assert.Equal(expectedDenominator, value.Denominator);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 2)]
    [InlineData(1, 0)]
    [InlineData(1_000_000_001, 1)]
    [InlineData(1, 1_000_000_001)]
    public void Nothing_that_is_not_a_positive_amount_within_the_family_schema_s_bound_is_one(long numerator, long denominator) =>
        Assert.Null(Rational.Of(numerator, denominator));

    [Theory]
    [InlineData("1.5", 3, 2)]
    [InlineData(".25", 1, 4)]
    [InlineData("0.333333", 333_333, 1_000_000)]
    [InlineData("2", 2, 1)]
    public void A_decimal_is_kept_exactly(string text, long numerator, long denominator)
    {
        var value = Rational.FromDecimal(text)!.Value;

        Assert.Equal((numerator, denominator), (value.Numerator, value.Denominator));
    }

    [Theory]
    [InlineData("0.1234567")]
    [InlineData("0")]
    [InlineData("0.0")]
    public void A_decimal_too_fine_or_of_nothing_is_none(string text) => Assert.Null(Rational.FromDecimal(text));

    [Theory]
    [InlineData(3, 2, "1 1/2")]
    [InlineData(1, 16, "1/16")]
    [InlineData(4, 1, "4")]
    [InlineData(19, 4, "4 3/4")]
    public void An_amount_is_written_as_a_cook_reads_it(long numerator, long denominator, string display) =>
        Assert.Equal(display, Rational.Of(numerator, denominator)!.Value.ToDisplay());

    [Fact]
    public void A_third_times_three_is_one_which_no_floating_point_promises()
    {
        var third = Rational.Of(1, 3)!.Value;

        Assert.Equal(Rational.Of(1, 1), Rational.Of(third.Numerator * 3, third.Denominator));
        Assert.True(Rational.Of(1, 3)!.Value < Rational.Of(1, 2)!.Value);
    }

    [Fact]
    public void A_range_needs_a_high_greater_than_its_low()
    {
        var one = Rational.Of(1, 1)!.Value;
        var two = Rational.Of(2, 1)!.Value;

        Assert.NotNull(LineQuantity.Range(one, two));
        Assert.Null(LineQuantity.Range(two, one));
        Assert.Null(LineQuantity.Range(one, one));
    }

    [Fact]
    public void A_quantity_survives_its_columns()
    {
        var range = LineQuantity.Range(Rational.Of(1, 2)!.Value, Rational.Of(3, 4)!.Value)!;
        var (kind, lowN, lowD, highN, highD) = QuantityColumns.Of(range);

        Assert.Equal(range, QuantityColumns.Read(kind, lowN, lowD, highN, highD));
        Assert.Equal(LineQuantity.ToTaste, QuantityColumns.Read(QuantityKinds.ToTaste, null, null, null, null));
        Assert.Null(QuantityColumns.Read(null, null, null, null, null));

        // A row no rule would have written — a range backwards, a zero — reads as no quantity, never a wrong one.
        Assert.Null(QuantityColumns.Read(QuantityKinds.Range, 3, 4, 1, 2));
        Assert.Null(QuantityColumns.Read(QuantityKinds.Amount, 0, 1, null, null));
    }
}
