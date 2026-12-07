using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Parsing;

/// <summary>
/// The ingredient line grammar part by part (RP.1.8, PC-143): every way an amount is written, the units and their
/// cases, ranges, to taste, optional, the bracketed asides, and the lines that go to a person on purpose.
/// </summary>
public sealed class GrammarTests
{
    private static readonly StarterCatalogue Catalogue = StarterCatalogue.Load();

    private static LineParse Parse(string text) =>
        IngredientLineParser.Complete(IngredientLineGrammar.Read(text), Catalogue.Hits);

    private static string? Key(LineParse parse) => parse.IngredientId is { } id ? Catalogue.Keys[id] : null;

    [Theory]
    [InlineData("2 cups flour", "2")]
    [InlineData("1.5 cups flour", "1 1/2")]
    [InlineData(".5 cup flour", "1/2")]
    [InlineData("0.25 cup flour", "1/4")]
    [InlineData("½ cup flour", "1/2")]
    [InlineData("1½ cups flour", "1 1/2")]
    [InlineData("1 ½ cups flour", "1 1/2")]
    [InlineData("1/2 cup flour", "1/2")]
    [InlineData("1 1/2 cups flour", "1 1/2")]
    [InlineData("1-1/2 cups flour", "1 1/2")]
    [InlineData("1⁄2 cup flour", "1/2")]
    [InlineData("1/16 tsp salt", "1/16")]
    [InlineData("4/8 cup flour", "1/2")]
    [InlineData("3 3/4 cups flour", "3 3/4")]
    [InlineData("1⅓ C water", "1 1/3")]
    [InlineData("one egg", "1")]
    [InlineData("Twelve eggs", "12")]
    [InlineData("a dozen eggs", "12")]
    [InlineData("an egg", "1")]
    public void Every_way_an_amount_is_written_is_read_exactly(string text, string amount)
    {
        var parse = Parse(text);

        Assert.Equal(QuantityKinds.Amount, parse.Quantity?.Kind);
        Assert.Equal(amount, parse.Quantity!.ToDisplay());
    }

    [Theory]
    [InlineData("2-3 cloves garlic", "2–3")]
    [InlineData("2–3 cloves garlic", "2–3")]
    [InlineData("2 to 3 cloves garlic", "2–3")]
    [InlineData("2 or 3 cloves garlic", "2–3")]
    [InlineData("1/2-3/4 cup flour", "1/2–3/4")]
    [InlineData("1 1/2 to 2 cups flour", "1 1/2–2")]
    public void A_range_is_read_with_its_low_and_its_high(string text, string range)
    {
        var parse = Parse(text);

        Assert.Equal(QuantityKinds.Range, parse.Quantity?.Kind);
        Assert.Equal(range, parse.Quantity!.ToDisplay());
        Assert.Equal("garlic", text.Contains("garlic", StringComparison.Ordinal) ? Key(parse) : "garlic");
    }

    [Fact]
    public void A_range_that_runs_backwards_keeps_no_quantity_and_goes_to_a_person()
    {
        var parse = Parse("3-2 cups flour");

        Assert.Null(parse.Quantity);
        Assert.Contains(ParseReasons.RangeReversed, parse.Reasons);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);
    }

    [Theory]
    [InlineData("1 T sugar", "tbsp", "T")]
    [InlineData("1 t sugar", "tsp", "t")]
    [InlineData("1 Tbsp sugar", "tbsp", "Tbsp")]
    [InlineData("1 tablespoon sugar", "tbsp", "tablespoon")]
    [InlineData("2 teaspoons sugar", "tsp", "teaspoons")]
    [InlineData("1 C sugar", "cup", "C")]
    [InlineData("1 c. sugar", "cup", "c.")]
    [InlineData("8 oz cheddar cheese", "oz", "oz")]
    [InlineData("2 fl oz milk", "fl-oz", "fl oz")]
    [InlineData("2 fluid ounces milk", "fl-oz", "fluid ounces")]
    [InlineData("1 lb. ground beef", "lb", "lb.")]
    [InlineData("2 pounds potatoes", "lb", "pounds")]
    [InlineData("200g flour", "g", "g")]
    [InlineData("1 kg potatoes", "kg", "kg")]
    [InlineData("250 mL milk", "ml", "mL")]
    [InlineData("1 L water", "l", "L")]
    [InlineData("1 pint milk", "pint", "pint")]
    [InlineData("1 qt water", "quart", "qt")]
    [InlineData("1 gallon water", "gallon", "gallon")]
    public void A_unit_is_read_as_catalog_s_key_and_the_author_s_word_is_kept(string text, string key, string word)
    {
        var parse = Parse(text);

        Assert.Equal(key, parse.UnitKey);
        Assert.Equal(word, parse.UnitText);
        Assert.Contains(parse.UnitKey, IngredientUnits.Keys);
    }

    [Theory]
    [InlineData("2 cloves garlic, minced", "cloves", "garlic")]
    [InlineData("1 can (15 oz) black beans", "can", "black-beans")]
    [InlineData("3 stalks of celery", "stalks", "celery")]
    [InlineData("2 medium stalks celery, chopped", "medium stalks", "celery")]
    [InlineData("Dash hot sauce", "Dash", "hot-sauce")]
    [InlineData("a pinch of salt", "pinch", "salt")]
    public void A_count_word_catalog_has_no_unit_for_is_kept_as_the_author_s_word(string text, string word, string ingredient)
    {
        var parse = Parse(text);

        Assert.Null(parse.UnitKey);
        Assert.Equal(word, parse.UnitText);
        Assert.Equal(ingredient, Key(parse));
    }

    [Fact]
    public void Bay_leaves_are_two_of_an_ingredient_and_leaves_is_no_unit()
    {
        var parse = Parse("2 bay leaves");

        Assert.Equal("2", parse.Quantity!.ToDisplay());
        Assert.Null(parse.UnitText);
        Assert.Equal("bay-leaf", Key(parse));
    }

    [Theory]
    [InlineData("Salt, to taste")]
    [InlineData("Ground black pepper to taste")]
    [InlineData("salt (to taste)")]
    public void To_taste_is_a_quantity_of_its_own_and_not_part_of_the_note(string text)
    {
        var parse = Parse(text);

        Assert.Equal(QuantityKinds.ToTaste, parse.Quantity?.Kind);
        Assert.Null(parse.Preparation);
        Assert.Equal(ParseStatuses.Parsed, parse.Status);
    }

    [Fact]
    public void An_amount_and_to_taste_keeps_the_amount()
    {
        var parse = Parse("1 tsp salt, or to taste");

        Assert.Equal(QuantityKinds.Amount, parse.Quantity?.Kind);
        Assert.Equal("salt", Key(parse));
    }

    [Theory]
    [InlineData("1 Tbsp sesame oil (optional)")]
    [InlineData("1 Tbsp sesame oil, optional")]
    [InlineData("Optional: 1 Tbsp sesame oil")]
    [InlineData("1 Tbsp sesame oil, if desired")]
    public void An_optional_line_says_so_and_the_word_is_not_part_of_the_note(string text)
    {
        var parse = Parse(text);

        Assert.True(parse.Optional);
        Assert.Equal("sesame-oil", Key(parse));
        Assert.Null(parse.Preparation);
    }

    [Fact]
    public void The_item_runs_to_the_first_comma_and_the_rest_is_the_preparation()
    {
        var parse = Parse("1 C onion, finely chopped");

        Assert.Equal("onion", parse.Item);
        Assert.Equal("finely chopped", parse.Preparation);
        Assert.Equal("onion", Key(parse));
    }

    [Fact]
    public void Describing_words_before_a_comma_join_the_item_they_describe()
    {
        var parse = Parse("12 oz boneless, skinless chicken breast, cut into thin strips");

        Assert.Equal("boneless, skinless chicken breast", parse.Item);
        Assert.Equal("cut into thin strips", parse.Preparation);
        Assert.Equal("chicken-breast", Key(parse));
        Assert.Equal(100, parse.Confidence);
    }

    [Fact]
    public void A_bracketed_aside_in_the_item_goes_to_the_note_and_the_item_is_looked_up_without_it()
    {
        var parse = Parse("1 C low-fat (1 percent) cottage cheese");

        Assert.Equal("low-fat cottage cheese", parse.Item);
        Assert.Equal("(1 percent)", parse.Preparation);
        Assert.Equal("cottage-cheese", Key(parse));
    }

    [Fact]
    public void A_can_s_size_is_a_package_size_and_costs_a_little()
    {
        var parse = Parse("1 can (14½ oz) crushed tomatoes");

        Assert.Equal("1", parse.Quantity!.ToDisplay());
        Assert.Equal("can", parse.UnitText);
        Assert.Contains(ParseReasons.PackageSize, parse.Reasons);
        Assert.Equal("crushed-tomatoes", Key(parse));
        Assert.Equal(95, parse.Confidence);
    }

    [Fact]
    public void A_second_measure_in_brackets_is_an_aside()
    {
        var parse = Parse("8 C (2 quarts) water");

        Assert.Equal("cup", parse.UnitKey);
        Assert.Contains(ParseReasons.AsideAmount, parse.Reasons);
        Assert.Equal("(2 quarts)", parse.Preparation);
    }

    [Fact]
    public void A_canned_food_is_looked_up_as_canned_first()
    {
        // "tomatoes" alone is the fresh one; out of a can they are the catalogue's canned tomatoes.
        var parse = Parse("1 can (1 lb) no-salt-added tomatoes, cut up");

        Assert.Equal("diced-tomatoes", Key(parse));
    }

    [Theory]
    [InlineData("1 Tbsp olive or canola oil")]
    [InlineData("Salt and pepper to taste")]
    [InlineData("½ tsp pumpkin pie spice or cinnamon")]
    [InlineData("1 C butter/margarine")]
    public void Two_ingredients_where_one_was_expected_are_never_guessed_between(string text)
    {
        var parse = Parse(text);

        Assert.Null(parse.IngredientId);
        Assert.Contains(ParseReasons.Alternatives, parse.Reasons);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);
    }

    [Fact]
    public void A_phrase_the_catalogue_knows_whole_is_matched_whole_even_with_and_in_it()
    {
        var parse = Parse("1 C half-and-half");

        Assert.Equal("half-and-half", Key(parse));
        Assert.Equal(ParseStatuses.Parsed, parse.Status);
    }

    [Theory]
    [InlineData("1 C (or 1 tsp dried) fresh basil")]
    [InlineData("1 Tbsp fresh basil, chopped (or 1 tsp dried)")]
    [InlineData("1 clove garlic, minced, or ⅛ tsp garlic powder")]
    [InlineData("½ C shiitake mushrooms (or substitute dried shiitake)")]
    [InlineData("1 Tbsp butter (or margarine)")]
    [InlineData("1 tsp vanilla extract, or almond extract")]
    [InlineData("1 C milk (or soy milk)")]
    [InlineData("1 C fresh pineapple, diced (or canned pineapple chunks in juice)")]
    public void Another_ingredient_offered_beside_the_line_goes_to_a_person(string text)
    {
        var parse = Parse(text);

        Assert.Contains(ParseReasons.AlternativeNoted, parse.Reasons);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);
    }

    [Theory]
    [InlineData("1 can (15 oz) chickpeas (or garbanzo beans), drained", "chickpeas")]
    [InlineData("1 can (15 oz) sweet corn, drained (or 2 ears fresh corn)", "corn")]
    public void An_alternative_that_is_the_same_ingredient_by_another_name_costs_nothing(string text, string ingredient)
    {
        var parse = Parse(text);

        Assert.Equal(ingredient, Key(parse));
        Assert.DoesNotContain(ParseReasons.AlternativeNoted, parse.Reasons);
        Assert.Equal(ParseStatuses.Parsed, parse.Status);
    }

    [Theory]
    [InlineData("1 tsp salt, black pepper")]
    [InlineData("1 tsp salt, freshly ground black pepper")]
    [InlineData("2 cups flour, sugar")]
    public void A_second_ingredient_after_the_comma_goes_to_a_person_rather_than_into_the_note(string text)
    {
        var parse = Parse(text);

        Assert.Contains(ParseReasons.AnotherIngredient, parse.Reasons);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);
    }

    [Theory]
    [InlineData("1 C onion, finely chopped")]
    [InlineData("12 oz salmon fillet, cut into 4 portions (3 oz each)")]
    [InlineData("1 orange, rinsed (for peel and juice)")]
    [InlineData("1 C carrots, rinsed and thinly sliced or shredded")]
    public void A_preparation_after_the_comma_costs_nothing(string text)
    {
        var parse = Parse(text);

        Assert.DoesNotContain(ParseReasons.AnotherIngredient, parse.Reasons);
        Assert.Equal(ParseStatuses.Parsed, parse.Status);
    }

    [Theory]
    [InlineData("one-half cup milk", "1/2")]
    [InlineData("one half cup milk", "1/2")]
    [InlineData("half a cup sugar", "1/2")]
    [InlineData("two-thirds cup sugar", "2/3")]
    [InlineData("three-quarters cup sugar", "3/4")]
    [InlineData("a quarter cup sugar", "1/4")]
    public void An_amount_written_in_words_is_read_exactly(string text, string amount)
    {
        var parse = Parse(text);

        Assert.Equal(amount, parse.Quantity!.ToDisplay());
        Assert.Equal("cup", parse.UnitKey);
    }

    [Theory]
    [InlineData("two to three cloves garlic", "2–3")]
    [InlineData("one or two cloves garlic", "1–2")]
    [InlineData("2 to three cloves garlic", "2–3")]
    public void A_range_written_in_words_is_read_as_one(string text, string range)
    {
        var parse = Parse(text);

        Assert.Equal(range, parse.Quantity!.ToDisplay());
        Assert.Equal("garlic", Key(parse));
    }

    [Fact]
    public void Half_and_half_is_an_ingredient_and_never_half_an_amount()
    {
        var parse = Parse("half-and-half, for serving");

        Assert.Null(parse.Quantity);
        Assert.Equal("half-and-half", Key(parse));
    }

    [Theory]
    [InlineData("1,000 g flour", "1000", "g")]
    [InlineData("1 L. milk", "1", "l")]
    public void A_thousands_separator_and_a_full_stop_after_a_unit_are_read(string text, string amount, string unit)
    {
        var parse = Parse(text);

        Assert.Equal(amount, parse.Quantity!.ToDisplay());
        Assert.Equal(unit, parse.UnitKey);
    }

    [Fact]
    public void Setting_whole_aside_never_turns_whole_wheat_flour_into_another_flour()
    {
        var catalogue = new Dictionary<string, IReadOnlyList<WordHit>>(StringComparer.Ordinal)
        {
            ["flour"] = [new WordHit(Guid.CreateVersion7(), IngredientStates.Active)],
        };

        var parse = IngredientLineParser.Complete(IngredientLineGrammar.Read("2 C whole wheat flour"), catalogue);

        Assert.Null(parse.IngredientId);
    }

    [Fact]
    public void A_compound_amount_keeps_no_figures_and_goes_to_a_person()
    {
        var parse = Parse("1 cup plus 2 tablespoons flour");

        Assert.Null(parse.Quantity);
        Assert.Null(parse.UnitKey);
        Assert.Equal("all-purpose-flour", Key(parse));
        Assert.Contains(ParseReasons.CompoundAmount, parse.Reasons);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);
    }

    [Fact]
    public void Juice_of_a_lemon_goes_to_a_person_rather_than_becoming_a_lemon()
    {
        var parse = Parse("Juice of 1 lemon");

        Assert.Null(parse.IngredientId);
        Assert.Null(parse.Quantity);
        Assert.Contains(ParseReasons.OfConstruction, parse.Reasons);
        Assert.DoesNotContain(ParseReasons.NoIngredient, parse.Reasons);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);
    }

    [Fact]
    public void A_heading_typed_as_a_line_goes_to_a_person()
    {
        var parse = Parse("For the sauce:");

        Assert.Equal([ParseReasons.Heading], parse.Reasons);
        Assert.Null(parse.Item);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);
    }

    [Fact]
    public void A_label_glued_to_a_line_is_set_aside_and_costs_a_little()
    {
        var parse = Parse("For sauce:2 Tbsp ketchup");

        Assert.Equal("2", parse.Quantity!.ToDisplay());
        Assert.Equal("ketchup", Key(parse));
        Assert.Contains(ParseReasons.LabelPrefix, parse.Reasons);
        Assert.Equal(90, parse.Confidence);
    }

    [Theory]
    [InlineData("6-inch wooden skewers")]
    [InlineData("1/0 cup flour")]
    public void A_figure_at_the_start_that_is_no_amount_is_said_to_be_unreadable(string text)
    {
        var parse = Parse(text);

        Assert.Null(parse.Quantity);
        Assert.Contains(ParseReasons.UnreadableAmount, parse.Reasons);
    }

    [Theory]
    [InlineData("a few sprigs thyme")]
    [InlineData("a little olive oil")]
    public void A_vague_article_is_no_amount(string text) => Assert.Null(Parse(text).Quantity);

    [Fact]
    public void An_unknown_ingredient_stays_unknown_and_goes_to_a_person()
    {
        var parse = Parse("1 Tbsp lemon juice");

        Assert.Null(parse.IngredientId);
        Assert.Equal("lemon juice", parse.Item);
        Assert.Equal([ParseReasons.NoIngredient], parse.Reasons);
        Assert.Equal(40, parse.Confidence);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);

        // The figures are read anyway, so the person confirms rather than retypes them.
        Assert.Equal("1", parse.Quantity!.ToDisplay());
        Assert.Equal("tbsp", parse.UnitKey);
    }

    [Theory]
    [InlineData("1 C peanut butter")]
    [InlineData("1 C almond butter")]
    [InlineData("½ C fresh peanut butter")]
    public void Describing_words_are_never_food_so_peanut_butter_never_becomes_butter(string text)
    {
        // A catalogue with butter and without peanut butter: a line of peanut butter must not become butter.
        var catalogue = new Dictionary<string, IReadOnlyList<WordHit>>(StringComparer.Ordinal)
        {
            ["butter"] = [new WordHit(Guid.CreateVersion7(), IngredientStates.Active)],
        };

        var parse = IngredientLineParser.Complete(IngredientLineGrammar.Read(text), catalogue);

        Assert.Null(parse.IngredientId);
        Assert.Equal(ParseStatuses.NeedsReview, parse.Status);
    }

    [Theory]
    [InlineData("ground")]
    [InlineData("dried")]
    [InlineData("frozen")]
    [InlineData("canned")]
    [InlineData("smoked")]
    [InlineData("red")]
    [InlineData("sweet")]
    [InlineData("hot")]
    public void A_word_that_makes_a_different_ingredient_is_never_set_aside(string word)
    {
        // "ground cinnamon" is not "cinnamon" once a catalogue has both, and "dried basil" is not "basil".
        Assert.DoesNotContain("basil", IngredientLineGrammar.Shortened($"{word} basil"));
    }

    [Fact]
    public void Describing_words_are_set_aside_one_at_a_time_so_the_nearest_match_wins()
    {
        Assert.Equal(["plain yogurt", "yogurt"], IngredientLineGrammar.Shortened("nonfat plain yogurt"));

        var parse = Parse("⅓ C nonfat plain yogurt");
        Assert.Equal("plain-yogurt", Key(parse));
        Assert.Equal([ParseReasons.ModifiersDropped], parse.Reasons);
        Assert.Equal(90, parse.Confidence);
    }

    [Fact]
    public void A_retired_ingredient_s_word_is_reserved_and_matches_nothing()
    {
        var retired = Guid.CreateVersion7();
        var catalogue = new Dictionary<string, IReadOnlyList<WordHit>>(StringComparer.Ordinal)
        {
            ["vinegar"] = [new WordHit(retired, IngredientStates.Retired)],

            // Its plural would match an active one if the reserved word did not stop the lookup.
            ["vinegars"] = [new WordHit(Guid.CreateVersion7(), IngredientStates.Active)],
        };

        var parse = IngredientLineParser.Complete(IngredientLineGrammar.Read("¼ C vinegar"), catalogue);

        Assert.Null(parse.IngredientId);
        Assert.Contains(ParseReasons.NoIngredient, parse.Reasons);
    }

    [Fact]
    public void A_word_two_ingredients_share_for_a_moment_means_neither()
    {
        var catalogue = new Dictionary<string, IReadOnlyList<WordHit>>(StringComparer.Ordinal)
        {
            ["scallion"] =
            [
                new WordHit(Guid.CreateVersion7(), IngredientStates.Active),
                new WordHit(Guid.CreateVersion7(), IngredientStates.Active),
            ],
        };

        var parse = IngredientLineParser.Complete(IngredientLineGrammar.Read("2 scallion"), catalogue);

        Assert.Null(parse.IngredientId);
        Assert.Contains(ParseReasons.NoIngredient, parse.Reasons);
    }

    [Fact]
    public void A_plural_is_matched_by_the_fixed_english_rules_and_says_so()
    {
        var parse = Parse("2 mangos, peeled");

        Assert.Equal("mango", Key(parse));
        Assert.Equal([ParseReasons.Inflected], parse.Reasons);
        Assert.Equal(95, parse.Confidence);
    }

    [Fact]
    public void The_original_text_is_never_changed_by_reading_it()
    {
        const string text = "  1½ C  boneless, skinless chicken breast, cut into thin strips (optional) ";
        var reading = IngredientLineGrammar.Read(text);

        Assert.Equal("  1½ C  boneless, skinless chicken breast, cut into thin strips (optional) ", text);
        Assert.Equal("boneless, skinless chicken breast", reading.Item);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("((((((")]
    [InlineData("))) ,,, ;;; —")]
    [InlineData("1 1 1 1 1 1")]
    [InlineData("999999999999 cups flour")]
    [InlineData("1/999999999999 cup flour")]
    [InlineData("½½½ cup")]
    [InlineData("For:")]
    public void Any_text_is_read_without_throwing(string text)
    {
        var parse = Parse(text);

        Assert.InRange(parse.Confidence, 0, 100);
        Assert.Equal(parse.Confidence >= ParseReasons.Threshold ? ParseStatuses.Parsed : ParseStatuses.NeedsReview, parse.Status);
    }

    [Fact]
    public void The_confidence_rule_is_one_hundred_less_each_reason_s_cost_never_below_zero()
    {
        Assert.Equal(100, ParseReasons.Confidence([]));
        Assert.Equal(85, ParseReasons.Confidence([ParseReasons.ModifiersDropped, ParseReasons.Inflected]));
        Assert.Equal(90, ParseReasons.Confidence([ParseReasons.ModifiersDropped, ParseReasons.ModifiersDropped]));
        Assert.Equal(0, ParseReasons.Confidence([ParseReasons.NoIngredient, ParseReasons.Heading]));

        // Every reason has a cost, and any one of the reasons that mean "the parser does not know" sends a line to a
        // person on its own.
        foreach (var reason in new[]
        {
            ParseReasons.NoIngredient, ParseReasons.Alternatives, ParseReasons.CompoundAmount, ParseReasons.OfConstruction,
            ParseReasons.RangeReversed, ParseReasons.Heading, ParseReasons.AlternativeNoted, ParseReasons.AnotherIngredient,
        })
        {
            Assert.True(ParseReasons.Confidence([reason]) < ParseReasons.Threshold, reason);
        }

        // And none of the small ones does alone.
        foreach (var reason in new[]
        {
            ParseReasons.LabelPrefix, ParseReasons.ModifiersDropped, ParseReasons.Inflected, ParseReasons.PackageSize,
            ParseReasons.AsideAmount, ParseReasons.NoteTooLong,
        })
        {
            Assert.True(ParseReasons.Confidence([reason]) >= ParseReasons.Threshold, reason);
        }
    }
}
