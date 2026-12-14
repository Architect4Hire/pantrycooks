using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Domain;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// What Catalog records in the funnel (RP.0.11): an answered ingredient lookup, as a search — how many words were
/// asked about and whether the catalogue knew them, never the words themselves, and never the asker unless that
/// account consented.
/// </summary>
public sealed class FunnelTests : IAsyncLifetime
{
    private readonly LookupCaller caller = new();
    private ServiceTestHost<CatalogDbContext> host = null!;

    public async ValueTask InitializeAsync() =>
        host = await ServiceTestHost<CatalogDbContext>.CreateAsync(CatalogDomain.ServiceName, services =>
        {
            CatalogDomain.AddCatalog(services);
            services.AddSingleton<ICurrentCaller>(caller);
        });

    public ValueTask DisposeAsync() => host.DisposeAsync();

    private Task<T> Catalog<T>(Func<ICatalogFacade, Task<T>> call) =>
        host.InScopeAsync(provider => call(provider.GetRequiredService<ICatalogFacade>()));

    private async Task LookUpAsync(string query)
    {
        Assert.True((await Catalog(catalog => catalog.LookupAsync(query, CatalogVocabulary.DefaultLocale, CancellationToken.None))).Succeeded);
        await host.WriteAnalyticsAsync();
    }

    private Task CreateAsync(string key, string singular, string? plural = null) =>
        host.InScopeAsync(async provider => Assert.True((await provider.GetRequiredService<IIngredientAdminFacade>()
            .CreateAsync(New(key, singular, plural), CancellationToken.None)).Succeeded));

    [Fact]
    public async Task An_answered_lookup_is_recorded_as_a_search_with_its_counts_and_not_its_words()
    {
        await CreateAsync("cherry-tomato", "cherry tomato", "cherry tomatoes");

        await LookUpAsync("cherry tomatoes");

        var row = Assert.Single(await host.AnalyticsAsync());
        Assert.Equal(AnalyticsEventNames.SearchPerformed, row.EventName);
        Assert.Equal(CatalogDomain.ServiceName, row.Service);

        var fields = JsonDocument.Parse(row.Fields).RootElement;
        Assert.Equal("ingredient-lookup", fields.GetProperty("surface").GetString());
        Assert.Equal(2, fields.GetProperty("termCount").GetInt32());
        Assert.Equal(1, fields.GetProperty("resultCount").GetInt32());

        // The words are nowhere in the row, in any shape.
        Assert.DoesNotContain("cherry", row.Fields, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tomato", row.Fields, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_lookup_the_catalogue_cannot_answer_counts_no_results()
    {
        await LookUpAsync("fennel pollen");

        var fields = JsonDocument.Parse(Assert.Single(await host.AnalyticsAsync()).Fields).RootElement;
        Assert.Equal(0, fields.GetProperty("resultCount").GetInt32());
        Assert.Equal(2, fields.GetProperty("termCount").GetInt32());
    }

    /// <summary>A refused request did nothing worth measuring, and is not counted as a search.</summary>
    [Fact]
    public async Task A_lookup_that_was_refused_records_nothing()
    {
        Assert.False((await Catalog(catalog => catalog.LookupAsync("  ", CatalogVocabulary.DefaultLocale, CancellationToken.None))).Succeeded);
        await host.WriteAnalyticsAsync();

        Assert.Empty(await host.AnalyticsAsync());
    }

    /// <summary>The type-ahead answers every keystroke; recording it would be noise (RP.0.11, PC-78).</summary>
    [Fact]
    public async Task The_type_ahead_is_not_recorded()
    {
        await CreateAsync("cherry-tomato", "cherry tomato", "cherry tomatoes");

        Assert.True((await Catalog(catalog => catalog.SuggestAsync("cher", CatalogVocabulary.DefaultLocale, null, CancellationToken.None))).Succeeded);
        await host.WriteAnalyticsAsync();

        Assert.Empty(await host.AnalyticsAsync());
    }

    /// <summary>
    /// Catalog names nobody, whoever asked and whatever they consented to: it has not declared that it erases an
    /// account's rows (<c>ErasesAnalyticsAccounts</c>, PC-82), and a row naming an account nobody erases would
    /// outlive the account. Its lookups are counts.
    /// </summary>
    [Fact]
    public async Task Every_row_is_a_count_because_catalog_does_not_erase_an_account_yet()
    {
        var account = Guid.NewGuid();

        caller.Consenting(account);
        await LookUpAsync("sumac");
        caller.NotConsenting(account);
        await LookUpAsync("sumac");
        caller.Anonymous();
        await LookUpAsync("sumac");

        var rows = await host.AnalyticsAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.Null(row.AccountId));
        Assert.All(rows, row => Assert.DoesNotContain(account.ToString(), row.Fields, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Who the lookup is from, as the gateway's validated token would say it.</summary>
    private sealed class LookupCaller : ICurrentCaller
    {
        public string? AccountId { get; private set; }

        public string? ServiceName => null;

        public bool IsUser { get; private set; }

        public bool IsService => false;

        public bool HasAnalyticsConsent { get; private set; }

        public IReadOnlyList<string> PlatformRoles => [];

        public void Consenting(Guid accountId) => (IsUser, AccountId, HasAnalyticsConsent) = (true, accountId.ToString(), true);

        public void NotConsenting(Guid accountId) => (IsUser, AccountId, HasAnalyticsConsent) = (true, accountId.ToString(), false);

        public void Anonymous() => (IsUser, AccountId, HasAnalyticsConsent) = (false, null, false);
    }
}
