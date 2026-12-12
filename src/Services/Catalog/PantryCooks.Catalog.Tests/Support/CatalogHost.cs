using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Domain;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Tests.Support;

/// <summary>
/// The Catalog domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>). Each call runs in a fresh scope, as
/// one request would. The catalogue starts empty; a test that wants the starter catalogue loads it.
/// </summary>
public sealed class CatalogHost : IAsyncDisposable
{
    public const string Locale = CatalogVocabulary.DefaultLocale;

    private CatalogHost(ServiceTestHost<CatalogDbContext> host) => Host = host;

    public ServiceTestHost<CatalogDbContext> Host { get; }

    public static async Task<CatalogHost> CreateAsync() =>
        new(await ServiceTestHost<CatalogDbContext>.CreateAsync(CatalogDomain.ServiceName, services => CatalogDomain.AddCatalog(services)));

    public Task<T> Catalog<T>(Func<ICatalogFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ICatalogFacade>()));

    public Task<T> Admin<T>(Func<IIngredientAdminFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IIngredientAdminFacade>()));

    public Task<T> Taxonomy<T>(Func<ITaxonomyFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ITaxonomyFacade>()));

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

    public ValueTask DisposeAsync() => Host.DisposeAsync();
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
