using PantryCooks.Search.Domain.Managers.Querying;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// A search request (RP.1.13, SR-01): the words as the server reads them, the orders it offers, paging by an opaque
/// cursor no further than the engine reaches, and a refusal — never a quiet clamp — for anything outside those.
/// </summary>
public class QueryTests
{
    private static async Task<SearchHost> WithRecipesAsync(int count, Func<int, string>? title = null)
    {
        var search = await SearchHost.CreateAsync();
        for (var index = 0; index < count; index++)
        {
            await search.DeliverAsync(Recipe(
                title?.Invoke(index) ?? $"Chicken {index:D3}",
                totalMinutes: index % 5 == 0 ? null : 10 + index,
                publishedAt: Published.AddDays(index)));
        }

        await search.RunIndexingAsync();
        return search;
    }

    [Fact]
    public async Task The_words_are_read_trimmed_and_an_empty_search_is_every_recipe()
    {
        await using var search = await WithRecipesAsync(3);

        var answer = await search.SearchAsync("  chicken \t 001  ");
        Assert.True(answer.Succeeded, answer.Error?.Code);
        Assert.Equal("chicken 001", answer.Value!.Query);
        Assert.Equal(SearchSorts.Relevance, answer.Value.Sort);
        Assert.Equal("Chicken 001", Assert.Single(answer.Value.Results).Title);

        var every = await search.SearchAsync(null);
        Assert.Equal(3, every.Value!.Total);
        Assert.False(every.Value.TotalIsEstimate);
    }

    [Fact]
    public async Task A_reader_pages_through_every_result_by_the_cursor_and_the_last_page_has_none()
    {
        await using var search = await WithRecipesAsync(7);

        var seen = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await search.SearchAsync("chicken", cursor: cursor, limit: 3);
            Assert.True(page.Succeeded, page.Error?.Code);
            seen.AddRange(page.Value!.Results.Select(result => result.Title));
            cursor = page.Value.NextCursor;
            pages++;
        }
        while (cursor is not null);

        Assert.Equal(3, pages);
        Assert.Equal(7, seen.Distinct().Count());
    }

    [Fact]
    public async Task Quickest_puts_a_recipe_with_no_times_last_and_newest_puts_the_latest_first()
    {
        await using var search = await WithRecipesAsync(6);

        var quickest = await search.SearchAsync("chicken", SearchSorts.Quickest);
        Assert.Equal([11, 12, 13, 14, null, null], quickest.Value!.Results.Select(result => result.TotalMinutes));

        var newest = await search.SearchAsync("chicken", "NEWEST");
        Assert.Equal("Chicken 005", newest.Value!.Results[0].Title);
        Assert.Equal(SearchSorts.Newest, newest.Value.Sort);
    }

    [Theory]
    [InlineData("q")]
    [InlineData("sort")]
    [InlineData("limit-low")]
    [InlineData("limit-high")]
    public async Task A_request_outside_the_bounds_is_refused_with_the_field_it_is_about(string what)
    {
        await using var search = await SearchHost.CreateAsync();

        var answer = what switch
        {
            "q" => await search.SearchAsync(new string('a', SearchLimits.QueryLength + 1)),
            "sort" => await search.SearchAsync("chicken", "cheapest"),
            "limit-low" => await search.SearchAsync("chicken", limit: 0),
            _ => await search.SearchAsync("chicken", limit: SearchLimits.MaxPageSize + 1),
        };

        Assert.Equal(SearchErrorCodes.QueryInvalid, answer.Error!.Code);
        Assert.Equal(what.StartsWith("limit", StringComparison.Ordinal) ? "limit" : what, Assert.Single(answer.Error.FieldErrors!.Keys));
        Assert.Empty(search.Index.Queries);
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("bzE6MA")] // o1:0 — the first page has no cursor.
    [InlineData("bzE6MTAwMA")] // o1:1000 — past what the engine reaches.
    [InlineData("eDE6MjQ")] // x1:24 — not one this service wrote.
    public async Task A_cursor_this_service_did_not_write_is_refused(string cursor)
    {
        await using var search = await SearchHost.CreateAsync();

        var answer = await search.SearchAsync("chicken", cursor: cursor);

        Assert.Equal(SearchErrorCodes.CursorInvalid, answer.Error!.Code);
        Assert.Empty(search.Index.Queries);
    }

    [Fact]
    public async Task Paging_stops_at_what_the_engine_can_reach_and_says_the_count_is_an_estimate()
    {
        await using var search = await WithRecipesAsync(3);
        search.Index.EstimateOverride = 25_000;

        // The page before the ceiling asks only for what remains under it, and offers no page past it.
        var last = await search.SearchAsync("chicken", cursor: "bzE6OTkw", limit: 24);
        Assert.Equal(10, Assert.Single(search.Index.Queries).Limit);
        Assert.Equal(990, search.Index.Queries[0].Offset);
        Assert.True(last.Value!.TotalIsEstimate);
        Assert.Null(last.Value.NextCursor);
    }

    [Fact]
    public async Task An_index_that_does_not_answer_is_said_to_be_unavailable()
    {
        await using var search = await SearchHost.CreateAsync();
        search.Index.Unavailable = true;

        var answer = await search.SearchAsync("chicken");

        Assert.Equal(SearchErrorCodes.IndexUnavailable, answer.Error!.Code);
    }
}
