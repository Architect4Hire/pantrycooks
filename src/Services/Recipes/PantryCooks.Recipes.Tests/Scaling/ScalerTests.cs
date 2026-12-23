using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Scaling;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Scaling;

/// <summary>
/// One line scaled (RP.2.1): only the measure it begins with changes, the rest is the author's own words, and a line
/// that cannot be scaled honestly says so (PC-228..PC-230).
/// </summary>
public sealed class ScalerTests
{
    private static readonly Lazy<StarterCatalogue> Catalogue = new(StarterCatalogue.Load);

    private static LineParse Parse(string text) =>
        IngredientLineParser.Complete(IngredientLineGrammar.Read(text), Catalogue.Value.Hits);

    private static RecipeScaledLineServiceModel Scale(string text, int to, int from = 4) =>
        RecipeScaler.Scale(text, Parse(text), RecipeScaler.Factor(to, from));

    // ---- The measure and the rest ------------------------------------------------------------------------

    [Theory]
    [InlineData("2 Tbsp olive oil", 6, "3 tbsp", "olive oil")]
    [InlineData("2 Tbsp olive oil", 8, "1/4 cup", "olive oil")] // 4 tbsp is ¼ cup
    [InlineData("1 1/2 cups whole milk", 2, "3/4 cup", "whole milk")]
    [InlineData("1½ cups whole milk", 2, "3/4 cup", "whole milk")]
    [InlineData("2 cans (15 oz each) chickpeas, drained", 6, "3 cans (15 oz each)", "chickpeas, drained")]
    [InlineData("1 (15 oz) can black beans", 8, "2 (15 oz) cans", "black beans")]
    [InlineData("2 medium stalks celery, sliced", 2, "1 medium stalk", "celery, sliced")]
    [InlineData("1 large egg", 8, "2", "large eggs")]
    [InlineData("4 cloves garlic", 1, "1 clove", "garlic")]
    [InlineData("1/2 tsp kosher salt, or to taste", 8, "1 tsp", "kosher salt, or to taste")]
    [InlineData("2-3 tsp ground cumin", 12, "2–3 tbsp", "ground cumin")] // 6–9 tsp, in the low end's unit
    [InlineData("1-2 tsp ground cumin", 8, "2–4 tsp", "ground cumin")]
    [InlineData("500 g chicken thighs", 12, "1.5 kg", "chicken thighs")]
    [InlineData("1 lb ground beef", 1, "4 oz", "ground beef")]
    public void Only_the_measure_changes_and_the_rest_is_the_author_s_own_words(string text, int to, string amount, string rest)
    {
        var scaled = Scale(text, to);

        Assert.Equal(ScaledLineStates.Scaled, scaled.State);
        Assert.Equal(amount, scaled.Amount);
        Assert.Equal(rest, scaled.Rest);
    }

    [Fact]
    public void The_scaled_amount_is_given_in_structure_too_with_the_unit_it_is_now_in()
    {
        var oil = Scale("2 tbsp olive oil", 1);
        Assert.Equal(new RecipeQuantityServiceModel(QuantityKinds.Amount, new RecipeRationalServiceModel(3, 2), null, null, "1 1/2"), oil.Quantity);
        Assert.Equal("tsp", oil.Unit);

        var cumin = Scale("2-3 tsp ground cumin", 12);
        Assert.Equal(
            new RecipeQuantityServiceModel(QuantityKinds.Range, null, new RecipeRationalServiceModel(2, 1), new RecipeRationalServiceModel(3, 1), "2–3"),
            cumin.Quantity);
        Assert.Equal("tbsp", cumin.Unit);

        // A count has no Catalog unit, and keeps the author's word in the amount.
        var garlic = Scale("4 cloves garlic", 1);
        Assert.Null(garlic.Unit);
    }

    // ---- Notes --------------------------------------------------------------------------------------------

    [Fact]
    public void A_count_is_never_a_third_and_says_when_it_was_raised_or_is_far_from_exact()
    {
        var third = Scale("1 large egg", 1, from: 3);
        Assert.Equal("1/2", third.Amount);
        Assert.Equal("large egg", third.Rest);
        Assert.Equal([ScaledLineNotes.Smallest], third.Notes);

        var three = Scale("1 large egg", 3, from: 4);
        Assert.Equal("1", three.Amount);
        Assert.Equal([ScaledLineNotes.About], three.Notes);

        Assert.Empty(Scale("2 large eggs", 2).Notes);
    }

    [Fact]
    public void Part_of_a_can_says_so_and_a_whole_number_of_cans_does_not()
    {
        Assert.Equal([ScaledLineNotes.PartOfPackage], Scale("2 cans (15 oz each) chickpeas", 3).Notes);
        Assert.Empty(Scale("2 cans (15 oz each) chickpeas", 2).Notes);

        // A clove is a count, not a package.
        Assert.Empty(Scale("2 cloves garlic", 3).Notes);
    }

    // ---- What is not scaled -------------------------------------------------------------------------------

    [Theory]
    [InlineData("Salt, to taste")]
    [InlineData("Lemon wedges, to serve")]
    [InlineData("Olive oil, salt and black pepper")]
    public void A_line_with_nothing_to_scale_is_as_written(string text) =>
        Assert.Equal(ScaledLineStates.AsWritten, Scale(text, 8).State);

    [Theory]
    [InlineData("A pinch of salt")]
    [InlineData("2 pinches of salt")]
    [InlineData("A handful of parsley, chopped")]
    [InlineData("1 cup plus 2 tbsp all-purpose flour")]
    [InlineData("Juice of 1 lemon")]
    [InlineData("For garnish: 1 tbsp parsley")]
    [InlineData("1 Tbsp lemon juice")] // waiting for a person: lemon juice is not in the starter catalogue (PC-145)
    public void A_line_with_an_amount_that_is_not_scaled_says_so(string text)
    {
        var scaled = Scale(text, 8);

        Assert.Equal(ScaledLineStates.NotScaled, scaled.State);
        Assert.Null(scaled.Amount);
        Assert.Null(scaled.Rest);
    }

    [Fact]
    public void A_line_no_save_has_parsed_is_not_scaled_and_neither_is_one_a_person_read_differently_from_its_words()
    {
        Assert.Equal(ScaledLineStates.NotScaled, RecipeScaler.Scale("2 tbsp olive oil", null, RecipeScaler.Factor(8, 4)).State);
        Assert.Equal(ScaledLineStates.AsWritten, RecipeScaler.Scale("Salt and pepper", null, RecipeScaler.Factor(8, 4)).State);

        // Whether a line has an amount is read from its words, trusted or not: "a pinch" is an amount either way.
        Assert.Equal(ScaledLineStates.NotScaled, RecipeScaler.Scale("A pinch of salt", null, RecipeScaler.Factor(8, 4)).State);
        Assert.Equal(ScaledLineStates.NotScaled, RecipeScaler.Scale("An onion", null, RecipeScaler.Factor(8, 4)).State);
        Assert.Equal(ScaledLineStates.AsWritten, RecipeScaler.Scale("A few sprigs of thyme", null, RecipeScaler.Factor(8, 4)).State);

        // A person said "2 peppers" is three: the words and the reading disagree, so neither is multiplied.
        var parse = Parse("2 tbsp olive oil") with
        {
            Status = ParseStatuses.Confirmed,
            Quantity = LineQuantity.Amount(Rational.Of(3, 1)!.Value),
        };
        Assert.Equal(ScaledLineStates.NotScaled, RecipeScaler.Scale("2 tbsp olive oil", parse, RecipeScaler.Factor(8, 4)).State);

        // A person's reading that agrees with the words is scaled like any trusted line.
        var agreed = Parse("2 tbsp olive oil") with { Status = ParseStatuses.Confirmed };
        Assert.Equal("1/4 cup", RecipeScaler.Scale("2 tbsp olive oil", agreed, RecipeScaler.Factor(8, 4)).Amount);
    }

    [Theory]
    [InlineData("2 tbsp (30 ml) olive oil")]
    [InlineData("1 cup (about 240 ml) whole milk")]
    public void A_line_with_a_second_measure_in_brackets_is_not_scaled_because_the_second_would_be_left_wrong(string text)
    {
        // Trusted as a person confirmed it, so only the second measure stands in the way.
        var parse = Parse(text) with { Status = ParseStatuses.Confirmed, Reasons = [] };

        Assert.Equal(ScaledLineStates.NotScaled, RecipeScaler.Scale(text, parse, RecipeScaler.Factor(8, 4)).State);
    }

    [Fact]
    public void A_container_s_size_in_brackets_is_not_a_second_measure()
    {
        Assert.Equal("4 cans (15 oz each)", Scale("2 cans (15 oz each) chickpeas", 8).Amount);
        Assert.Equal("2 (15 oz) cans", Scale("1 (15 oz) can black beans", 8).Amount);
    }

    [Fact]
    public void A_judged_amount_is_not_scaled_even_when_a_person_confirmed_the_line()
    {
        var parse = Parse("2 pinches salt") with { Status = ParseStatuses.Confirmed, Reasons = [] };

        Assert.Equal(ScaledLineStates.NotScaled, RecipeScaler.Scale("2 pinches salt", parse, RecipeScaler.Factor(8, 4)).State);
    }

    [Fact]
    public void A_count_names_no_Catalog_unit_each_included()
    {
        var parse = Parse("2 large eggs") with { Status = ParseStatuses.Confirmed, UnitKey = "each" };

        // The words say no unit, so a reading of "each" disagrees with them and is not scaled; one that agrees is a count.
        Assert.Equal(ScaledLineStates.NotScaled, RecipeScaler.Scale("2 large eggs", parse, RecipeScaler.Factor(8, 4)).State);
        Assert.Null(Scale("2 large eggs", 8).Unit);
        Assert.Null(Scale("2 cloves garlic", 8).Unit);
    }

    [Fact]
    public void An_amount_no_recipe_could_hold_is_not_scaled_rather_than_failing_the_read()
    {
        // The largest figure the grammar reads, a hundredfold, is past the family schema's bound on an amount.
        const string text = "999999999 large eggs";
        var parse = Parse(text) with { Status = ParseStatuses.Confirmed };
        Assert.NotNull(parse.Quantity);

        Assert.Equal(ScaledLineStates.NotScaled, RecipeScaler.Scale(text, parse, RecipeScaler.Factor(100, 1)).State);
        Assert.Equal(ScaledLineStates.Scaled, RecipeScaler.Scale(text, parse, RecipeScaler.Factor(1, 2)).State);
    }

    [Fact]
    public void A_count_after_describing_words_and_a_comma_takes_its_number()
    {
        Assert.Equal("large, ripe avocados", Scale("1 large, ripe avocado", 8).Rest);
    }

    // ---- The measure reader -------------------------------------------------------------------------------

    [Fact]
    public void The_measure_reader_finds_what_the_parser_found_and_where_it_ends()
    {
        var measure = IngredientLineGrammar.ReadMeasure("  2  medium  stalks (about 4 oz)  celery, sliced ")!;

        Assert.Equal(LineQuantity.Amount(Rational.Of(2, 1)!.Value), measure.Quantity);
        Assert.Equal(("medium", "stalks", "medium stalks"), (measure.Size, measure.UnitWord, measure.UnitText));
        Assert.Equal(["(about 4 oz)"], measure.AsidesAfter);
        Assert.Equal("celery, sliced", measure.Rest);

        Assert.Null(IngredientLineGrammar.ReadMeasure("A few sprigs of thyme"));
        Assert.Null(IngredientLineGrammar.ReadMeasure("Optional: 1 tsp chili flakes"));
        Assert.Null(IngredientLineGrammar.ReadMeasure("6-inch wooden skewers"));
    }

    // ---- Counted words ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("onion", true, "onions")]
    [InlineData("onions", false, "onion")]
    [InlineData("cherries", false, "cherry")]
    [InlineData("cherry", true, "cherries")]
    [InlineData("pies", false, "pie")]
    [InlineData("radish", true, "radishes")]
    [InlineData("boxes", false, "box")]
    [InlineData("tomato", true, "tomatoes")]
    [InlineData("tomatoes", false, "tomato")]
    [InlineData("bay leaves", false, "bay leaves")] // two words: left alone
    [InlineData("leaves", false, "leaf")]
    [InlineData("olives", false, "olive")]
    [InlineData("glass", true, "glasses")]
    [InlineData("asparagus", false, "asparagus")]
    [InlineData("Cloves", false, "Clove")]
    [InlineData("TBSP", false, "TBSP")]
    [InlineData("jalapeños", false, "jalapeños")] // not plain letters: left as written
    public void A_counted_word_takes_the_number_its_amount_needs(string word, bool plural, string expected) =>
        Assert.Equal(expected, EnglishCount.Inflect(word, plural));
}
