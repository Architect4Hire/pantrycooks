using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>The matching form every word is stored and compared in (RP.0.9's lookup rules).</summary>
public class TermNormalizerTests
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
        Assert.Equal(expected, TermNormalizer.Normalize(given));

    [Theory]
    [InlineData("berries", "berry")]
    [InlineData("tomatoes", "tomato")]
    [InlineData("radishes", "radish")]
    [InlineData("peaches", "peach")]
    [InlineData("leaves", "leaf")]
    [InlineData("carrots", "carrot")]
    [InlineData("cherry tomatoes", "cherry tomato")]
    public void The_english_plural_rules_offer_the_singular(string plural, string singular) =>
        Assert.Contains(singular, TermNormalizer.SingularCandidates(plural, "en-US"));

    [Fact]
    public void A_word_ending_in_a_double_s_is_not_a_plural() =>
        Assert.Empty(TermNormalizer.SingularCandidates("glass", "en-US"));

    [Fact]
    public void The_plural_rules_are_english_only() =>
        Assert.Empty(TermNormalizer.SingularCandidates("tomatoes", "fr-FR"));
}

/// <summary>
/// The free-text lookup (RP.0.9): a name, a stored plural, a synonym, ignoring case and accents; then the fixed English
/// plural rules; and an unknown ingredient is unknown — nothing is guessed.
/// </summary>
public sealed class LookupTests : IAsyncLifetime
{
    private CatalogHost catalog = null!;
    private AdminIngredientServiceModel zucchini = null!;
    private AdminIngredientServiceModel tomato = null!;

    public async ValueTask InitializeAsync()
    {
        catalog = await CatalogHost.CreateAsync();
        zucchini = await catalog.CreatedAsync(New("zucchini", "zucchini", "zucchini", synonyms: [Term("courgette", "courgettes")]));
        tomato = await catalog.CreatedAsync(New("tomato", "tomato", "tomatoes", synonyms: [Term("love apple")]));
        await catalog.CreatedAsync(New("jalapeno", "jalapeño", "jalapeños"));
        await catalog.CreatedAsync(New("blueberry", "blueberry", plural: null));
        await catalog.CreatedAsync(New("bay-leaf", "bay leaf", plural: null, aisle: "spices"));
    }

    public ValueTask DisposeAsync() => catalog.DisposeAsync();

    [Theory]
    [InlineData("zucchini", LookupKinds.Name, "zucchini")]
    [InlineData("Zucchini", LookupKinds.Name, "zucchini")]
    [InlineData("courgette", LookupKinds.Synonym, "courgette")]
    [InlineData("COURGETTES", LookupKinds.SynonymPlural, "courgettes")]
    [InlineData("  courgettes  ", LookupKinds.SynonymPlural, "courgettes")]
    public async Task A_name_or_synonym_or_its_plural_finds_the_ingredient(string query, string matchedBy, string matchedText)
    {
        var match = (await catalog.LookupAsync(query)).Value!.Match;

        Assert.NotNull(match);
        Assert.Equal(zucchini.Id, match.Id);
        Assert.Equal("zucchini", match.Name);
        Assert.Equal(matchedBy, match.MatchedBy);
        Assert.Equal(matchedText, match.MatchedText);
    }

    [Fact]
    public async Task A_stored_plural_finds_its_ingredient_as_a_plural()
    {
        var match = (await catalog.LookupAsync("tomatoes")).Value!.Match!;

        Assert.Equal(tomato.Id, match.Id);
        Assert.Equal(LookupKinds.NamePlural, match.MatchedBy);
        Assert.Equal("tomatoes", match.Plural);
    }

    [Theory]
    [InlineData("jalapeno")]
    [InlineData("JALAPEÑO")]
    [InlineData("jalapenos")]
    public async Task Accents_and_case_do_not_matter(string query) =>
        Assert.Equal("jalapeño", (await catalog.LookupAsync(query)).Value!.Match?.Name);

    [Theory]
    [InlineData("blueberries", "blueberry")]
    [InlineData("bay leaves", "bay leaf")]
    [InlineData("love apples", "tomato")]
    public async Task A_plural_nobody_stored_is_found_by_the_english_rules(string query, string name)
    {
        var match = (await catalog.LookupAsync(query)).Value!.Match!;

        Assert.Equal(name, match.Name);
        Assert.Equal(LookupKinds.Inflection, match.MatchedBy);
    }

    [Theory]
    [InlineData("dragonfruit")]
    [InlineData("zucchin")]
    [InlineData("courgete")]
    [InlineData("tomatoe soup")]
    public async Task An_unknown_ingredient_is_no_match_and_nothing_is_guessed(string query)
    {
        var answer = await catalog.LookupAsync(query);

        Assert.True(answer.Succeeded);
        Assert.Null(answer.Value!.Match);
        Assert.Equal(query, answer.Value.Query);
    }

    [Fact]
    public async Task A_retired_ingredient_is_not_offered_and_its_words_are_not_inflected_onto_another()
    {
        var retired = await catalog.Admin(admin => admin.RetireAsync(zucchini.Id, new IngredientStateViewModel(zucchini.Version), CancellationToken.None));
        Assert.True(retired.Succeeded);

        Assert.Null((await catalog.LookupAsync("zucchini")).Value!.Match);
        Assert.Null((await catalog.LookupAsync("courgettes")).Value!.Match);

        var reinstated = await catalog.Admin(admin => admin.ReinstateAsync(zucchini.Id, new IngredientStateViewModel(retired.Value!.Version), CancellationToken.None));
        Assert.True(reinstated.Succeeded);
        Assert.Equal(zucchini.Id, (await catalog.LookupAsync("courgette")).Value!.Match?.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    public async Task A_query_with_no_letters_is_refused_on_its_field(string query)
    {
        var answer = await catalog.LookupAsync(query);

        Assert.Equal(CatalogErrorCodes.LookupInvalid, answer.Error?.Code);
        Assert.True(answer.Error!.FieldErrors.ContainsKey("q"));
    }

    [Fact]
    public async Task A_locale_the_catalogue_does_not_serve_is_refused()
    {
        var answer = await catalog.Catalog(facade => facade.LookupAsync("zucchini", "fr-FR", CancellationToken.None));

        Assert.Equal(CatalogErrorCodes.LookupInvalid, answer.Error?.Code);
        Assert.True(answer.Error!.FieldErrors.ContainsKey("locale"));
    }

    [Fact]
    public async Task Suggestions_rank_the_word_itself_first_then_words_that_start_with_it_one_per_ingredient()
    {
        await catalog.CreatedAsync(New("cherry-tomato", "cherry tomato", "cherry tomatoes"));
        await catalog.CreatedAsync(New("tomatillo", "tomatillo", "tomatillos"));

        var items = (await catalog.Catalog(facade => facade.SuggestAsync("tomat", null, null, CancellationToken.None))).Value!.Items;

        Assert.Equal(["tomato", "tomatillo", "cherry tomato"], items.Select(item => item.Name));

        var exact = (await catalog.Catalog(facade => facade.SuggestAsync("tomato", null, null, CancellationToken.None))).Value!.Items;
        Assert.Equal("tomato", exact[0].Name);
        Assert.Equal(LookupKinds.Name, exact[0].MatchedBy);
        Assert.Single(exact, item => item.Id == tomato.Id);
    }

    [Fact]
    public async Task Suggestions_leave_out_retired_ingredients_and_respect_the_limit()
    {
        await catalog.Admin(admin => admin.RetireAsync(zucchini.Id, new IngredientStateViewModel(zucchini.Version), CancellationToken.None));

        Assert.Empty((await catalog.Catalog(facade => facade.SuggestAsync("zucc", null, null, CancellationToken.None))).Value!.Items);
        Assert.Equal(CatalogErrorCodes.LookupInvalid,
            (await catalog.Catalog(facade => facade.SuggestAsync("tom", null, 21, CancellationToken.None))).Error?.Code);
        Assert.Single((await catalog.Catalog(facade => facade.SuggestAsync("b", null, 1, CancellationToken.None))).Value!.Items);
    }

    [Fact]
    public async Task An_ingredient_read_by_key_says_every_unreviewed_allergen_is_not_confirmed()
    {
        await catalog.CreatedAsync(New("butter", "butter", aisle: "dairy-eggs", allergens: [Contains("milk"), DoesNotContain("sesame")]));

        var butter = (await catalog.Catalog(facade => facade.GetIngredientAsync("butter", null, CancellationToken.None))).Value!;

        Assert.Equal(9, butter.Allergens.Count);
        Assert.Equal(AllergenStatuses.Contains, butter.Allergens.Single(flag => flag.Allergen == "milk").Status);
        Assert.Equal(AllergenStatuses.DoesNotContain, butter.Allergens.Single(flag => flag.Allergen == "sesame").Status);
        Assert.All(butter.Allergens.Where(flag => flag.Allergen is not ("milk" or "sesame")), flag =>
        {
            Assert.Equal(AllergenStatuses.NotConfirmed, flag.Status);
            Assert.Null(flag.Source);
        });
        Assert.Equal("Dairy and eggs", butter.Aisle?.Name);
    }

    [Fact]
    public async Task An_unknown_key_is_not_found() =>
        Assert.Equal(CatalogErrorCodes.IngredientNotFound,
            (await catalog.Catalog(facade => facade.GetIngredientAsync("no-such-thing", null, CancellationToken.None))).Error?.Code);
}
