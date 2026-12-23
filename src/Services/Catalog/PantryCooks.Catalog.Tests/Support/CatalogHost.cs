using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Api.Consumers;
using PantryCooks.Catalog.Domain;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Catalog.Tests.Support;

/// <summary>
/// The Catalog domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>). Each call runs in a fresh scope, as
/// one request would. The catalogue starts empty; a test that wants the starter catalogue loads it.
/// </summary>
public sealed class CatalogHost : IAsyncDisposable
{
    public const string Locale = CatalogVocabulary.DefaultLocale;

    private CatalogHost(ServiceTestHost<CatalogDbContext> host, TestCaller caller)
    {
        Host = host;
        Caller = caller;

        // The editors' routes are the Editor role's (RP.0.9), and the admin audit log records who acted (RP.3.1).
        caller.SignedIn(EditorAccountId, PlatformRoleNames.Editor);
    }

    public ServiceTestHost<CatalogDbContext> Host { get; }

    /// <summary>Who is asking: <see cref="EditorAccountId"/>, signed in as an editor, unless a test says otherwise.</summary>
    public TestCaller Caller { get; }

    /// <summary>The account the host's editor requests come from by default.</summary>
    public Guid EditorAccountId { get; } = Guid.CreateVersion7();

    public static async Task<CatalogHost> CreateAsync()
    {
        var caller = new TestCaller();

        return new(
            await ServiceTestHost<CatalogDbContext>.CreateAsync(
                CatalogDomain.ServiceName,
                services =>
                {
                    CatalogDomain.AddCatalog(services);
                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging.Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller);
    }

    public Task<T> Catalog<T>(Func<ICatalogFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ICatalogFacade>()));

    public Task<T> Admin<T>(Func<IIngredientAdminFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IIngredientAdminFacade>()));

    public Task<T> Taxonomy<T>(Func<ITaxonomyFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ITaxonomyFacade>()));

    /// <summary>The taxonomy manager's boundary (AD-04, RP.4.5), in a fresh scope as one request would be.</summary>
    public Task<T> TaxonomyAdmin<T>(Func<ITaxonomyAdminFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ITaxonomyAdminFacade>()));

    /// <summary>Creates a term that must succeed; its editors' view.</summary>
    public async Task<AdminTaxonomyTermServiceModel> CreatedTermAsync(CreateTaxonomyTermViewModel input)
    {
        var created = await TaxonomyAdmin(admin => admin.CreateAsync(input, CancellationToken.None));
        Assert.True(created.Succeeded, Explain(created.Error));
        return created.Value!;
    }

    /// <summary>What a refusal said, for an assertion message.</summary>
    public static string Explain(OperationError? error) =>
        error is null
            ? "no error"
            : error.Code + " " + string.Join("; ", error.FieldErrors.Select(pair => $"{pair.Key}: {string.Join(" ", pair.Value)}"));

    public Task<bool> ImportStarterTaxonomyAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IStarterCatalogueFacade>().ImportStarterTaxonomyAsync(CancellationToken.None));

    public Task<bool> ImportStarterAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IStarterCatalogueFacade>().ImportEmbeddedAsync(CancellationToken.None));

    /// <summary>Loads the starter diet review (RP.1.9) as the loader does after the starter catalogue.</summary>
    public Task<bool> ImportStarterDietsAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IStarterCatalogueFacade>().ImportStarterDietsAsync(CancellationToken.None));

    /// <summary>Loads the starter measure review (RP.2.2) as the loader does after the starter catalogue.</summary>
    public Task<bool> ImportStarterMeasuresAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IStarterCatalogueFacade>().ImportStarterMeasuresAsync(CancellationToken.None));

    public Task<OperationResult<IngredientLookupServiceModel>> LookupAsync(string query) =>
        Catalog(catalog => catalog.LookupAsync(query, Locale, CancellationToken.None));

    public Task<OperationResult<AdminIngredientServiceModel>> CreateAsync(CreateIngredientViewModel input) =>
        Admin(admin => admin.CreateAsync(input, CancellationToken.None));

    /// <summary>Creates an ingredient that must succeed; its editors' view.</summary>
    public async Task<AdminIngredientServiceModel> CreatedAsync(CreateIngredientViewModel input)
    {
        var created = await CreateAsync(input);
        Assert.True(created.Succeeded, created.Error?.Code + " " + string.Join("; ", created.Error?.FieldErrors.Select(pair => $"{pair.Key}: {string.Join(" ", pair.Value)}") ?? []));
        return created.Value!;
    }

    /// <summary>Delivers one <c>Identity.AccountDeletionRequested.v1</c> through the consumer host, as the broker would.</summary>
    public Task<DeliveryResult> DeliverDeletionAsync(string accountId, Action<Envelope>? envelope = null) =>
        Host.DeliverAsync(new AccountDeletionRequestedV1(accountId, Host.Clock.UtcNow), envelope);

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}

/// <summary>Taxonomy-term requests, built the way the taxonomy manager builds them (AD-04, RP.4.5).</summary>
public static class Terms
{
    public static TaxonomyTermWordsViewModel Words(
        string name, string? lede = null, IReadOnlyList<string?>? paragraphs = null, string locale = CatalogHost.Locale) =>
        new(locale, name, lede, paragraphs);

    public static CreateTaxonomyTermViewModel New(
        string facet, string key, string name, string? lede = null, IReadOnlyList<string?>? paragraphs = null) =>
        new(facet, key, [Words(name, lede, paragraphs)]);

    /// <summary>The same words as the term has now, at its version, with a change applied.</summary>
    public static SaveTaxonomyTermViewModel Save(
        AdminTaxonomyTermServiceModel current, Func<SaveTaxonomyTermViewModel, SaveTaxonomyTermViewModel>? change = null)
    {
        var save = new SaveTaxonomyTermViewModel(
            current.Version,
            [.. current.Words.Select(words => new TaxonomyTermWordsViewModel(words.Locale, words.Name, words.Lede, [.. words.Paragraphs]))]);
        return change is null ? save : change(save);
    }
}

/// <summary>Ingredient requests, built the way the editor screen builds them.</summary>
public static class Ingredients
{
    public const string RegulatoryCitation = "FD&C Act §201(qq) major food allergen.";
    public const string ReviewCitation = "Reviewed by an editor against the nine major food allergens.";

    public static IngredientTermViewModel Term(string singular, string? plural = null, string locale = CatalogHost.Locale) =>
        new(locale, singular, plural);

    public static AllergenFlagViewModel Contains(string allergen) =>
        new(allergen, AllergenStatuses.Contains, AllergenSources.RegulatoryList, RegulatoryCitation);

    public static AllergenFlagViewModel DoesNotContain(string allergen) =>
        new(allergen, AllergenStatuses.DoesNotContain, AllergenSources.EditorReview, ReviewCitation);

    public static CreateIngredientViewModel New(
        string key,
        string singular,
        string? plural = null,
        IReadOnlyList<IngredientTermViewModel?>? synonyms = null,
        string? aisle = "produce",
        DensityViewModel? density = null,
        IReadOnlyList<AllergenFlagViewModel?>? allergens = null,
        IReadOnlyList<NutritionLinkViewModel?>? nutrition = null) =>
        new(key, [Term(singular, plural)], synonyms ?? [], aisle, density, allergens ?? [], nutrition ?? []);

    /// <summary>The same fields as a save, at <paramref name="version"/>.</summary>
    public static SaveIngredientViewModel Save(AdminIngredientServiceModel current, Func<SaveIngredientViewModel, SaveIngredientViewModel>? change = null)
    {
        var save = new SaveIngredientViewModel(
            current.Version,
            [.. current.Names.Select(name => new IngredientTermViewModel(name.Locale, name.Singular, name.Plural))],
            [.. current.Synonyms.Select(synonym => new IngredientTermViewModel(synonym.Locale, synonym.Singular, synonym.Plural))],
            current.Aisle,
            current.Density is { } density ? new DensityViewModel(density.Grams, density.Amount, density.Unit, density.Citation) : null,
            [.. current.Allergens.Select(flag => new AllergenFlagViewModel(flag.Allergen, flag.Status, flag.Source, flag.Citation))],
            [.. current.Nutrition.Select(link => new NutritionLinkViewModel(link.Source, link.ExternalId))]);
        return change is null ? save : change(save);
    }
}
