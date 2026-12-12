using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using PantryCooks.Catalog.Contracts;

using PantryCooks.Search.Domain.Gateways;

using PantryCooks.Search.Domain.Managers.Documents;

using PantryCooks.Search.Domain.Managers.Projection;

using PantryCooks.Search.Domain.Managers.Querying;

using PantryCooks.Search.Tests.Support;

using static PantryCooks.Search.Tests.Support.TestMessages;



namespace PantryCooks.Search.Tests.Search;



/// <summary>

/// Including and leaving out ingredients (RP.1.15, SR-02): "chicken, no mushrooms". A word that is Catalog's means its

/// ingredient and every other word for it — leaving one out leaves out its synonyms too, the prompt's restriction — and

/// any other word means only itself. Matching is by a line's trusted parse or by any run of words in it, broad on purpose.

/// </summary>

public class IngredientFilterTests

{

    private static readonly Guid Courgette = Guid.CreateVersion7();

    private static readonly Guid Mushroom = Guid.CreateVersion7();



    private static async Task<SearchHost> KitchenAsync()

    {

        var search = await SearchHost.CreateAsync();

        await search.DeliverAsync(Ingredient("courgette", ["courgette", "courgettes", "zucchini", "zucchinis"], Courgette));

        await search.DeliverAsync(Ingredient("mushroom", ["mushroom", "mushrooms", "button mushroom", "button mushrooms"], Mushroom));



        await search.DeliverAsync(Recipe("Zucchini fritters", lines: ["2 zucchini, grated", "1 egg"]));

        await search.DeliverAsync(Recipe("Mushroom risotto", lines: ["300 g arborio rice", "250 g button mushrooms, sliced"]));



        // A line whose words say nothing of mushrooms, but whose trusted parse named one.

        await search.DeliverAsync(Recipe("Forest toast", lines: ["a handful of chestnut fungi", "2 slices sourdough"], ingredientIds: [Mushroom, null]));

        await search.DeliverAsync(Recipe("Chicken soup", lines: ["1 litre chicken stock", "2 carrots"]));

        await search.DeliverAsync(Recipe("Chicken traybake", lines: ["6 boneless chicken thighs", "250 g mushrooms"]));

        await search.DeliverAsync(Recipe("Satay noodles", lines: ["3 tbsp peanut butter", "200 g noodles"]));



        await search.RunIndexingAsync();

        return search;

    }



    private static async Task<List<string>> TitlesAsync(

        SearchHost search, IReadOnlyList<string?>? include = null, IReadOnlyList<string?>? exclude = null)

    {

        var answer = await search.SearchAsync(null, include: include, exclude: exclude);

        Assert.True(answer.Succeeded, answer.Error?.Code);

        return [.. answer.Value!.Results.Select(result => result.Title).Order(StringComparer.Ordinal)];

    }



    [Fact]

    public async Task Including_a_Catalog_word_finds_recipes_that_say_any_of_its_other_words()

    {

        await using var search = await KitchenAsync();



        Assert.Equal(["Zucchini fritters"], await TitlesAsync(search, include: ["Courgette"]));

    }



    [Fact]

    public async Task Leaving_an_ingredient_out_leaves_out_its_synonyms_plurals_and_every_line_parsed_as_it()

    {

        await using var search = await KitchenAsync();



        // "mushroom" is Catalog's: "button mushrooms" and "mushrooms" go by its words, the fungi toast by its parse.

        Assert.Equal(

            ["Chicken soup", "Satay noodles", "Zucchini fritters"],

            await TitlesAsync(search, exclude: ["mushroom"]));

    }



    [Fact]

    public async Task Chicken_no_mushrooms_finds_what_says_chicken_and_never_a_mushroom()

    {

        await using var search = await KitchenAsync();



        // "chicken" is no one ingredient in Catalog: it is the word, found in chicken stock and chicken thighs alike.

        Assert.Equal(["Chicken soup", "Chicken traybake"], await TitlesAsync(search, include: ["chicken"]));

        Assert.Equal(["Chicken soup"], await TitlesAsync(search, include: ["chicken"], exclude: ["mushrooms"]));

    }



    [Fact]

    public async Task Every_include_must_hold()

    {

        await using var search = await KitchenAsync();



        Assert.Equal(["Chicken traybake"], await TitlesAsync(search, include: ["chicken", "mushrooms"]));

        Assert.Empty(await TitlesAsync(search, include: ["chicken", "zucchini"]));

    }



    [Fact]

    public async Task A_word_Catalog_does_not_hold_is_broad_on_purpose_and_never_more_than_itself()

    {

        await using var search = await KitchenAsync();



        // Leaving out butter leaves out peanut butter: too much rather than too little.

        Assert.DoesNotContain("Satay noodles", await TitlesAsync(search, exclude: ["butter"]));



        // A word is matched whole: "rice" is a word of "arborio rice", and "eggs" is no word of "1 egg".

        Assert.Equal(["Mushroom risotto"], await TitlesAsync(search, include: ["rice"]));

        Assert.Empty(await TitlesAsync(search, include: ["eggs"]));

    }



    [Fact]

    public async Task A_word_two_active_ingredients_hold_means_only_itself()

    {

        await using var search = await KitchenAsync();



        // A copy applying two messages out of order can hold "zucchini" under two ingredients for a moment.

        await search.DeliverAsync(Ingredient("zucchini-squash", ["zucchini", "summer squash"]));



        var query = await QueryForAsync(search, include: ["zucchini"]);

        var filter = Assert.Single(query.Ingredients);

        Assert.Empty(filter.IngredientIds);

        Assert.Equal(["zucchini"], filter.Phrases);

    }



    [Fact]

    public async Task A_retired_ingredients_word_means_only_itself_and_a_merged_ones_lines_count_as_the_survivors()

    {

        await using var search = await KitchenAsync();

        var duplicate = Guid.CreateVersion7();

        await search.DeliverAsync(Ingredient("champignon", [], duplicate, state: IngredientStates.Merged, mergedInto: Mushroom));

        await search.DeliverAsync(Ingredient("courgette", ["courgette", "zucchini"], Courgette, version: 2, state: IngredientStates.Retired));



        var mushroom = Assert.Single((await QueryForAsync(search, exclude: ["mushrooms"])).Ingredients);

        Assert.Equal([Mushroom.ToString("D"), duplicate.ToString("D")], mushroom.IngredientIds);



        var courgette = Assert.Single((await QueryForAsync(search, include: ["courgette"])).Ingredients);

        Assert.Empty(courgette.IngredientIds);

        Assert.Equal(["courgette"], courgette.Phrases);

    }



    [Fact]

    public async Task An_ingredients_new_words_replace_its_old_ones_for_a_search()

    {

        await using var search = await KitchenAsync();

        await search.DeliverAsync(Ingredient("courgette", ["courgette", "marrow"], Courgette, version: 2));



        Assert.Equal(["courgette", "marrow"], Assert.Single((await QueryForAsync(search, include: ["marrow"])).Ingredients).Phrases);

        Assert.Empty(Assert.Single((await QueryForAsync(search, include: ["zucchini"])).Ingredients).IngredientIds);

        Assert.Equal(2, await search.Host.QueryAsync(context => context.IngredientWords.CountAsync(word => word.IngredientId == Courgette)));

    }



    [Fact]

    public async Task The_answer_says_the_ingredients_as_the_server_read_them_each_once()

    {

        await using var search = await KitchenAsync();



        var answer = await search.SearchAsync(null, include: ["  Crème-Fraîche ", "", "creme fraiche", null], exclude: ["Mushrooms"]);



        Assert.True(answer.Succeeded, answer.Error?.Code);

        Assert.Equal(["creme fraiche"], answer.Value!.Include);

        Assert.Equal(["mushrooms"], answer.Value.Exclude);

    }



    [Theory]

    [InlineData("too-many", "exclude")]

    [InlineData("too-long", "include")]

    [InlineData("too-many-words", "include")]

    [InlineData("no-letters", "exclude")]

    [InlineData("both-ways", "exclude")]

    public async Task Ingredients_outside_the_bounds_are_refused_with_the_field_they_are_about(string what, string field)

    {

        await using var search = await SearchHost.CreateAsync();



        var answer = what switch

        {

            "too-many" => await search.SearchAsync(

                null, include: [.. Enumerable.Range(0, 6).Select(index => $"item {index}")], exclude: [.. Enumerable.Range(0, 5).Select(index => $"other {index}")]),

            "too-long" => await search.SearchAsync(null, include: [new string('a', IngredientTokens.MaxLength + 1)]),

            "too-many-words" => await search.SearchAsync(null, include: ["extra virgin cold pressed olive oil"]),

            "no-letters" => await search.SearchAsync(null, exclude: ["!!!"]),

            _ => await search.SearchAsync(null, include: ["Mushrooms"], exclude: ["mushrooms"]),

        };



        Assert.Equal(SearchErrorCodes.QueryInvalid, answer.Error!.Code);

        Assert.Equal(field, Assert.Single(answer.Error.FieldErrors!.Keys));

        Assert.Empty(search.Index.Queries);

    }



    [Fact]

    public async Task A_search_without_ingredients_asks_the_index_for_none()

    {

        await using var search = await KitchenAsync();



        Assert.Empty((await QueryForAsync(search)).Ingredients);

        Assert.Null(MeilisearchIndexGateway.FilterFor([], []));

    }



    [Fact]

    public void The_engine_is_asked_for_every_include_and_against_every_exclude_by_id_or_phrase()

    {

        var filter = MeilisearchIndexGateway.FilterFor(

        [

            new IngredientFilter(false, [], ["chicken"]),

            new IngredientFilter(true, ["0193a000-0000-7000-8000-000000000001"], ["mushroom", "mushrooms"]),

            new IngredientFilter(false, [], ["say \"when\\"]),

        ],
        []);



        Assert.Equal(

            "ingredientPhrases EXISTS AND (ingredientPhrases IN [\"chicken\"]) AND "

            + "NOT (ingredientIds IN [\"0193a000-0000-7000-8000-000000000001\"] OR ingredientPhrases IN [\"mushroom\", \"mushrooms\"]) AND "

            + "(ingredientPhrases IN [\"say \\\"when\\\\\"])",

            filter);

    }



    [Fact]

    public void A_line_is_indexed_by_every_run_of_up_to_four_words_in_matching_form_each_once()

    {

        var phrases = IngredientTokens.PhrasesOf(["2 Boneless, skinless chicken breasts", "1 tbsp crème fraîche", "Chicken"]);



        Assert.Contains("boneless skinless chicken breasts", phrases);

        Assert.Contains("creme fraiche", phrases);

        Assert.Contains("2 boneless skinless chicken", phrases);

        Assert.DoesNotContain("2 boneless skinless chicken breasts", phrases);

        Assert.Single(phrases, phrase => phrase == "chicken");

    }



    [Fact]

    public void The_longest_phrase_a_line_is_indexed_by_is_the_longest_word_in_Catalogs_starter()

    {

        // Search's own copy of the starter's words (RP.1.14's fixture): a Catalog word longer than a line's longest

        // phrase could only ever be found by a line's parse, and a search for it would quietly find less.

        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "starter-words.json")));

        var longest = fixture.RootElement.GetProperty("ingredients").EnumerateArray()

            .SelectMany(ingredient => ingredient.GetProperty("names").EnumerateArray().Concat(ingredient.GetProperty("synonyms").EnumerateArray()))

            .Max(word => word.GetString()!.Split(' ').Length);



        Assert.Equal(IngredientTokens.MaxPhraseWords, longest);

    }



    [Fact]

    public async Task A_document_carries_its_lines_phrases()

    {

        await using var search = await KitchenAsync();



        var risotto = search.Index.Documents.Values.Single(document => document.Title == "Mushroom risotto");

        Assert.Contains("button mushrooms", risotto.IngredientPhrases);

        Assert.Contains("arborio rice", risotto.IngredientPhrases);

        Assert.Contains("ingredientPhrases", SearchIndexSchema.Filterable);

        Assert.DoesNotContain("ingredientPhrases", SearchIndexSchema.Searchable);

    }



    [Fact]

    public async Task A_new_document_shape_is_rebuilt_from_the_copy_once_and_resumes_where_it_stopped()

    {

        await using var search = await KitchenAsync();

        var ids = await search.Host.QueryAsync(context => context.RecipeDocuments.OrderBy(document => document.RecipeId)

            .Select(document => document.RecipeId).ToListAsync());



        // A rebuild for this shape that stopped after the first two recipes.

        await search.Host.QueryAsync(context =>

        {

            context.BackfillProgress.Add(new BackfillProgress

            {

                Name = BackfillProgress.IndexRebuild(SearchIndexSchema.DocumentVersion),

                ResumeAfter = ids[1],

                UpdatedAt = Published,

            });

            return context.SaveChangesAsync();

        });



        Assert.Equal(ids.Count - 2, await search.Indexing(facade => facade.BootstrapAsync(CancellationToken.None)));

        Assert.Equal(0, await search.Indexing(facade => facade.BootstrapAsync(CancellationToken.None)));



        var done = await search.Host.QueryAsync(context => context.BackfillProgress.AsNoTracking()

            .SingleAsync(row => row.Name == BackfillProgress.IndexRebuild(SearchIndexSchema.DocumentVersion)));

        Assert.NotNull(done.CompletedAt);

    }



    [Fact]

    public async Task An_index_built_before_the_shape_moved_is_rebuilt_from_the_copy()

    {

        await using var search = await KitchenAsync();



        // The engine holds every document, written before this version's rebuild was ever recorded.

        Assert.Equal(6, await search.Indexing(facade => facade.BootstrapAsync(CancellationToken.None)));

    }



    private static async Task<IndexQuery> QueryForAsync(

        SearchHost search, IReadOnlyList<string?>? include = null, IReadOnlyList<string?>? exclude = null)

    {

        var answer = await search.SearchAsync(null, include: include, exclude: exclude);

        Assert.True(answer.Succeeded, answer.Error?.Code);

        return search.Index.Queries[^1];

    }

}

