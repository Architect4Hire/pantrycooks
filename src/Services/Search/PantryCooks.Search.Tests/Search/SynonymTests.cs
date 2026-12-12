using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Documents;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// The index's synonyms are Catalog's ingredient words (RP.1.13, PC-180): one list in PantryCooks, kept by Catalog's
/// editors, and never a synonym that would join two ingredients.
/// </summary>
public class SynonymTests
{
    private static IngredientWords Active(params string[] words) => new(Guid.CreateVersion7(), IngredientStates.Active, words);

    [Fact]
    public void Every_word_of_an_ingredient_means_each_of_its_others()
    {
        var synonyms = SynonymSets.Build([Active("zucchini", "zucchinis", "courgette", "courgettes")]);

        Assert.Equal(["zucchini", "zucchinis", "courgettes"], synonyms["courgette"]);
        Assert.Equal(["zucchinis", "courgette", "courgettes"], synonyms["zucchini"]);
    }

    [Fact]
    public void A_multi_word_synonym_is_kept_whole()
    {
        var synonyms = SynonymSets.Build([Active("cilantro", "coriander leaves", "fresh coriander")]);

        Assert.Contains("cilantro", synonyms["coriander leaves"]);
    }

    [Fact]
    public void A_retired_or_merged_ingredient_and_an_ingredient_with_one_word_add_nothing()
    {
        var synonyms = SynonymSets.Build(
        [
            new IngredientWords(Guid.CreateVersion7(), IngredientStates.Retired, ["lard", "pork fat"]),
            new IngredientWords(Guid.CreateVersion7(), IngredientStates.Merged, ["aubergine", "eggplant"]),
            Active("salt"),
        ]);

        Assert.Empty(synonyms);
    }

    [Fact]
    public void A_word_held_by_two_active_ingredients_means_neither()
    {
        var synonyms = SynonymSets.Build([Active("cilantro", "coriander"), Active("coriander seed", "coriander")]);

        Assert.False(synonyms.ContainsKey("coriander"));
        Assert.DoesNotContain(synonyms.Values.SelectMany(words => words), word => word == "coriander");
    }

    [Fact]
    public void A_word_s_synonyms_stop_at_the_engine_s_limit()
    {
        var synonyms = SynonymSets.Build([Active([.. Enumerable.Range(0, 60).Select(index => $"word {index}")])]);

        Assert.Equal(SynonymSets.MaxPerWord, synonyms["word 0"].Count());
    }
}
