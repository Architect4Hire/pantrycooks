using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Api.Consumers;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Commerce.Domain.Gateways.Catalog;
using PantryCooks.Commerce.Domain.Managers.Ads;
using PantryCooks.Commerce.Domain.Managers.Affiliates;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Commerce.Tests.Support;

/// <summary>
/// The Commerce domain on in-memory SQLite. Each call runs in a fresh scope, as one request or one handler would. It
/// starts empty; a test fills Commerce's copy of Catalog the way the broker does, by delivering Catalog's events.
/// </summary>
public sealed class CommerceHost : IAsyncDisposable
{
    private CommerceHost(ServiceTestHost<CommerceDbContext> host, TestCaller caller, FakeCatalog catalog)
    {
        (Host, Caller, Catalog) = (host, caller, catalog);
        caller.SignedIn(EditorAccountId, PlatformRoleNames.Editor);
    }

    public ServiceTestHost<CommerceDbContext> Host { get; }

    public TestCaller Caller { get; }

    /// <summary>Catalog's internal read, as the backfill sees it.</summary>
    internal FakeCatalog Catalog { get; }

    public Guid EditorAccountId { get; } = Guid.CreateVersion7();

    /// <param name="ads">What this deployment decides about display ads. Left alone there are none.</param>
    public static async Task<CommerceHost> CreateAsync(Action<AdOptions>? ads = null)
    {
        var caller = new TestCaller();
        var catalog = new FakeCatalog();

        return new(
            await ServiceTestHost<CommerceDbContext>.CreateAsync(
                CommerceDomain.ServiceName,
                services =>
                {
                    CommerceDomain.AddCommerce(services);
                    services.Configure<AdOptions>(options => ads?.Invoke(options));
                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.Replace(ServiceDescriptor.Singleton<ICatalogSubjectGateway>(catalog));
                    services.AddScoped<TaxonomyTermChangedConsumer>();
                    services.AddScoped<IngredientChangedConsumer>();
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging
                    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()
                    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>()
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller,
            catalog);
    }

    /// <summary>Signs in as somebody holding <paramref name="roles"/>.</summary>
    public CommerceHost As(params string[] roles)
    {
        Caller.SignedIn(Guid.CreateVersion7(), roles);
        return this;
    }

    public CommerceHost AsEditor()
    {
        Caller.SignedIn(EditorAccountId, PlatformRoleNames.Editor);
        return this;
    }

    public Task<T> Desk<T>(Func<IAffiliateDeskFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IAffiliateDeskFacade>()));

    /// <summary>One call as a public page makes it.</summary>
    public Task<T> Page<T>(Func<IAffiliatePlacementFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IAffiliatePlacementFacade>()));

    public Task<int> BackfillAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<ICatalogSubjectFacade>().BackfillAsync(CancellationToken.None));

    /// <summary>Delivers a term through the consumer host, which must take it.</summary>
    public async Task<Guid> EquipmentAsync(
        string key, string? name = null, string state = TaxonomyTermStates.Active, int version = 1, Guid? id = null, Guid? into = null)
    {
        var term = Subjects.Equipment(key, name, state, version, id, into);
        Assert.Equal(DeliveryKind.Completed, (await Host.DeliverAsync(term)).Kind);
        return term.TermId;
    }

    /// <summary>Delivers an ingredient through the consumer host, which must take it.</summary>
    public async Task<Guid> IngredientAsync(
        string key, string? name = null, string state = IngredientStates.Active, int version = 1, Guid? id = null, Guid? into = null)
    {
        var ingredient = Subjects.Ingredient(key, name, state, version, id, into);
        Assert.Equal(DeliveryKind.Completed, (await Host.DeliverAsync(ingredient)).Kind);
        return ingredient.IngredientId;
    }

    /// <summary>Adds a link, which must succeed. The clock moves first, so the newest is the last one added.</summary>
    public async Task<AffiliateLinkDeskServiceModel> LinkedAsync(
        Guid subjectId,
        string kind = AffiliateSubjectKinds.Equipment,
        string product = "Lodge 6-quart Dutch oven",
        string retailer = "Amazon",
        string url = "https://shop.example.com/dutch-oven?tag=pantrycooks-20")
    {
        Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var created = await Desk(desk => desk.CreateAsync(
            new CreateAffiliateLinkViewModel(kind, subjectId, product, retailer, url), CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        return created.Value!;
    }

    public async Task<AffiliateLinkDeskServiceModel> TurnedOffAsync(AffiliateLinkDeskServiceModel link)
    {
        Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var off = await Desk(desk => desk.TurnOffAsync(link.Id, new AffiliateLinkStateViewModel(link.Version), CancellationToken.None));
        Assert.True(off.Succeeded, off.Error?.Code);
        return off.Value!;
    }

    /// <summary>The links a recipe page is told, which must be answered.</summary>
    public async Task<IReadOnlyList<AffiliateLinkServiceModel>> OnRecipeAsync(string equipment = "", string ingredients = "")
    {
        var read = await Page(page => page.ForRecipeAsync(equipment, ingredients, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        return read.Value!.Links;
    }

    public static OperationError Refused<T>(OperationResult<T> result, string code, params string[] fields)
    {
        Assert.False(result.Succeeded);
        Assert.Equal(code, result.Error!.Code);
        Assert.Equal(fields.Order(StringComparer.Ordinal), result.Error.FieldErrors.Keys.Order(StringComparer.Ordinal));
        return result.Error;
    }

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}

/// <summary>Catalog's facts as Catalog would publish them.</summary>
public static class Subjects
{
    public static TaxonomyTermChangedV1 Equipment(
        string key, string? name = null, string state = TaxonomyTermStates.Active, int version = 1, Guid? id = null, Guid? into = null) =>
        new(id ?? Guid.CreateVersion7(), TaxonomyFacets.Equipment, key, state, version,
            [new TaxonomyTermNameV1(TaxonomyLocales.Default, name ?? Named(key))], into);

    /// <summary>A merged ingredient has no words left: Catalog hands them to the survivor.</summary>
    public static IngredientChangedV1 Ingredient(
        string key, string? name = null, string state = IngredientStates.Active, int version = 1, Guid? id = null, Guid? into = null) =>
        new(id ?? Guid.CreateVersion7(), key, state, into, version,
            state == IngredientStates.Merged ? [] : [new IngredientNameV1(TaxonomyLocales.Default, name ?? Named(key), null)], []);

    /// <summary>"dutch-oven" as "Dutch oven".</summary>
    public static string Named(string key) => char.ToUpperInvariant(key[0]) + key[1..].Replace('-', ' ');
}

/// <summary>Catalog's internal read, as the backfill sees it through its Gateway.</summary>
internal sealed class FakeCatalog : ICatalogSubjectGateway
{
    public List<SubjectUpdate> Equipment { get; } = [];

    /// <summary>The ingredients, one page per entry.</summary>
    public List<IReadOnlyList<SubjectUpdate>> IngredientPages { get; } = [];

    /// <summary>When set, a read throws it, as an unreachable Catalog does.</summary>
    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<SubjectUpdate>> ListEquipmentAsync(CancellationToken cancellationToken) =>
        Failure is { } failure ? throw failure : Task.FromResult<IReadOnlyList<SubjectUpdate>>(Equipment);

    public Task<(IReadOnlyList<SubjectUpdate> Subjects, string? Next)> ListIngredientsAsync(string? after, CancellationToken cancellationToken)
    {
        var page = after is null ? 0 : int.Parse(after, System.Globalization.CultureInfo.InvariantCulture);
        return Task.FromResult<(IReadOnlyList<SubjectUpdate>, string?)>((
            page < IngredientPages.Count ? IngredientPages[page] : [],
            page + 1 < IngredientPages.Count ? (page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : null));
    }
}
