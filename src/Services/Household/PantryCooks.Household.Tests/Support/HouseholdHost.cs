using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Household.Api.Consumers;
using PantryCooks.Household.Domain;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Gateways.Catalog;
using PantryCooks.Household.Domain.Gateways.Mail;
using PantryCooks.Household.Domain.Gateways.Realtime;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Household.Domain.Managers.Catalog;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Realtime;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Household.Tests.Support;

/// <summary>
/// The Household domain on in-memory SQLite. Each call runs in a fresh scope as one person's one request, entering the
/// household by its slug exactly as a route does.
/// </summary>
public sealed class HouseholdHost : IAsyncDisposable
{
    private HouseholdHost(
        ServiceTestHost<HouseholdDbContext> host,
        TestCaller caller,
        RecordingMail mail,
        FakeRecipes recipes,
        FakeCatalog catalog,
        RecordingLive live) =>
        (Host, Caller, Mail, Recipes, Catalog, Live) = (host, caller, mail, recipes, catalog, live);

    public ServiceTestHost<HouseholdDbContext> Host { get; }

    public TestCaller Caller { get; }

    internal RecordingMail Mail { get; }

    /// <summary>Recipes' shopping read, as Household's gateway sees it.</summary>
    internal FakeRecipes Recipes { get; }

    /// <summary>Catalog's ingredients and aisles, as Household's gateway reads them when it fills its copy (RP.5.4).</summary>
    internal FakeCatalog Catalog { get; }

    /// <summary>What the household's open pages were told, in order (SL-06, RP.5.7).</summary>
    internal RecordingLive Live { get; }

    public static async Task<HouseholdHost> CreateAsync(Action<HouseholdOptions>? configure = null)
    {
        var caller = new TestCaller();
        var mail = new RecordingMail();
        var recipes = new FakeRecipes();
        var catalog = new FakeCatalog();
        var live = new RecordingLive();
        return new(
            await ServiceTestHost<HouseholdDbContext>.CreateAsync(
                HouseholdDomain.ServiceName,
                services =>
                {
                    HouseholdDomain.AddHouseholds(services);
                    services.Configure<HouseholdOptions>(options => configure?.Invoke(options));
                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.Replace(ServiceDescriptor.Singleton<IInvitationMailGateway>(mail));
                    services.Replace(ServiceDescriptor.Scoped<IRecipeShoppingGateway>(_ => recipes));
                    services.Replace(ServiceDescriptor.Scoped<ICatalogGateway>(_ => catalog));
                    services.Replace(ServiceDescriptor.Singleton<IHouseholdLive>(live));
                    services.AddScoped<AccountRegisteredConsumer>();
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                    services.AddScoped<IngredientChangedConsumer>();
                },
                messaging => messaging
                    .Subscribe<AccountRegisteredV1, AccountRegisteredConsumer>()
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()
                    .Subscribe<Catalog.Contracts.IngredientChangedV1, IngredientChangedConsumer>()),
            caller,
            mail,
            recipes,
            catalog,
            live);
    }

    /// <summary>Fills the copy of Catalog's aisles and ingredients, as the service does when it starts (RP.5.4).</summary>
    public Task<int> CatalogFilledAsync()
    {
        Caller.Anonymous();
        return Host.InScopeAsync(provider => provider.GetRequiredService<ICatalogCopyFacade>().BackfillAsync(CancellationToken.None));
    }

    /// <summary>One request by <paramref name="account"/> that is about no household.</summary>
    public Task<T> AsAsync<T>(Guid account, Func<IServiceProvider, Task<T>> request)
    {
        Caller.SignedIn(account);
        return Host.InScopeAsync(request);
    }

    /// <summary>One request by <paramref name="account"/> on a route of the household at <paramref name="slug"/>.</summary>
    public Task<OperationResult<T>> InAsync<T>(Guid account, string slug, Func<IServiceProvider, Task<OperationResult<T>>> request) =>
        AsAsync(account, async provider =>
        {
            var entered = await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, CancellationToken.None);
            return entered.Succeeded ? await request(provider) : entered.Error;
        });

    public async Task<OperationResult> InAsync(Guid account, string slug, Func<IServiceProvider, Task<OperationResult>> request) =>
        await AsAsync(account, async provider =>
        {
            var entered = await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, CancellationToken.None);
            return entered.Succeeded ? await request(provider) : entered;
        });

    public Task<OperationResult<HouseholdServiceModel>> Read(Guid account, string slug) =>
        InAsync(account, slug, provider => provider.GetRequiredService<IHouseholdFacade>().GetAsync(CancellationToken.None));

    public Task<OperationResult<HouseholdServiceModel>> Remove(Guid account, string slug, Guid memberId) =>
        InAsync(account, slug, provider => provider.GetRequiredService<IHouseholdFacade>().RemoveMemberAsync(memberId, CancellationToken.None));

    public Task<OperationResult<HouseholdServiceModel>> HandOver(Guid account, string slug, Guid memberId) =>
        InAsync(account, slug, provider => provider.GetRequiredService<IHouseholdFacade>().HandOverAsync(memberId, CancellationToken.None));

    public Task<OperationResult> Leave(Guid account, string slug) =>
        InAsync(account, slug, provider => provider.GetRequiredService<IHouseholdFacade>().LeaveAsync(CancellationToken.None));

    public Task<OperationResult<HouseholdServiceModel>> Rename(Guid account, string slug, string? name, int version = 1) =>
        InAsync(account, slug, provider => provider.GetRequiredService<IHouseholdFacade>()
            .RenameAsync(new RenameHouseholdViewModel(version, name), CancellationToken.None));

    public Task<OperationResult<HouseholdServiceModel>> RenameYourself(Guid account, string slug, string? name) =>
        InAsync(account, slug, provider => provider.GetRequiredService<IHouseholdFacade>()
            .RenameYourselfAsync(new RenameYourselfViewModel(name), CancellationToken.None));

    public Task<OperationResult<InvitationMadeServiceModel>> Invite(Guid account, string slug, string? email = null) =>
        InAsync(account, slug, provider => provider.GetRequiredService<IInvitationFacade>()
            .CreateAsync(new CreateInvitationViewModel(email), CancellationToken.None));

    public Task<OperationResult> Cancel(Guid account, string slug, Guid invitationId) =>
        InAsync(account, slug, provider => provider.GetRequiredService<IInvitationFacade>()
            .CancelAsync(invitationId, CancellationToken.None));

    public Task<OperationResult<InvitationPreviewServiceModel>> Preview(Guid account, string? token) =>
        AsAsync(account, provider => provider.GetRequiredService<IInvitationFacade>()
            .PreviewAsync(new InvitationTokenViewModel(token), CancellationToken.None));

    public Task<OperationResult<HouseholdServiceModel>> Accept(Guid account, string? token, string? name = "Sam") =>
        AsAsync(account, provider => provider.GetRequiredService<IInvitationFacade>()
            .AcceptAsync(new AcceptInvitationViewModel(token, name), CancellationToken.None));

    public Task<OperationResult<HouseholdServiceModel>> Create(Guid account, string? name = "The Felkins", string? yourName = "Robert") =>
        AsAsync(account, provider => provider.GetRequiredService<IHouseholdFacade>()
            .CreateAsync(new CreateHouseholdViewModel(name, yourName), CancellationToken.None));

    public async Task<IReadOnlyList<HouseholdSummaryServiceModel>> ListAsync(Guid account)
    {
        var listed = await AsAsync(account, provider => provider.GetRequiredService<IHouseholdFacade>().ListAsync(CancellationToken.None));
        Assert.True(listed.Succeeded, listed.Error?.Code);
        return listed.Value.Households;
    }

    public async Task<int> SweepAsync()
    {
        Caller.Anonymous();
        return await Host.InScopeAsync(provider => provider.GetRequiredService<IInvitationFacade>().SweepAsync(CancellationToken.None));
    }

    /// <summary>A shared household with <paramref name="owner"/> in it, which must be made.</summary>
    public async Task<string> SharedAsync(Guid owner, string name = "The Felkins", string yourName = "Robert") =>
        Succeeded(await Create(owner, name, yourName)).Slug;

    /// <summary>Invites and accepts, both of which must succeed. The clock moves first, so people join in order.</summary>
    public async Task<HouseholdMemberServiceModel> JoinedAsync(Guid owner, string slug, Guid account, string name)
    {
        Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var joined = Succeeded(await Accept(account, await LinkTokenAsync(owner, slug), name));
        return joined.Members.Single(member => member.IsYou);
    }

    /// <summary>The token of a new link into the household.</summary>
    public async Task<string> LinkTokenAsync(Guid owner, string slug) =>
        TokenOf(Succeeded(await Invite(owner, slug)).Link!);

    public static string TokenOf(string link) => link[(link.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length)..];

    /// <summary>An event of Identity's, delivered through the consumer host with nobody signed in.</summary>
    public Task<DeliveryResult> RegisteredAsync(Guid account)
    {
        Caller.Anonymous();
        return Host.DeliverAsync(new AccountRegisteredV1(account.ToString(), Host.Clock.UtcNow));
    }

    public Task<DeliveryResult> DeletedAsync(Guid account)
    {
        Caller.Anonymous();
        return Host.DeliverAsync(new AccountDeletionRequestedV1(account.ToString(), Host.Clock.UtcNow));
    }

    /// <summary>What the database holds, whoever it belongs to.</summary>
    internal Task<List<T>> RowsAsync<T>() where T : class =>
        Host.QueryAsync(context => context.Set<T>().IgnoreQueryFilters().AsNoTracking().ToListAsync());

    public static T Succeeded<T>(OperationResult<T> result)
    {
        Assert.True(result.Succeeded, result.Error?.Code);
        return result.Value!;
    }

    public static OperationError Refused<T>(OperationResult<T> result, string code, params string[] fields)
    {
        Assert.False(result.Succeeded);
        return Refused(result.Error!, code, fields);
    }

    public static OperationError Refused(OperationResult result, string code, params string[] fields)
    {
        Assert.False(result.Succeeded);
        return Refused(result.Error!, code, fields);
    }

    private static OperationError Refused(OperationError error, string code, string[] fields)
    {
        Assert.Equal(code, error.Code);
        Assert.Equal(fields.Order(StringComparer.Ordinal), error.FieldErrors.Keys.Order(StringComparer.Ordinal));
        return error;
    }

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}

/// <summary>
/// The household's open pages, as the facades see them (SL-06, RP.5.7): every notice they were given, with the
/// household it was for. Nothing here is a transport — what the notice <i>is</i> is what these tests are about.
/// </summary>
internal sealed class RecordingLive : IHouseholdLive
{
    public List<(Guid HouseholdId, HouseholdLiveNotice Notice)> Told { get; } = [];

    /// <summary>When set, the transport is broken: announcing throws, as a gateway to anything may.</summary>
    public bool Broken { get; set; }

    public Task AnnounceAsync(Guid householdId, HouseholdLiveNotice notice, CancellationToken cancellationToken)
    {
        Told.Add((householdId, notice));
        return Broken
            ? throw new InvalidOperationException("The household's pages could not be reached.")
            : Task.CompletedTask;
    }
}

/// <summary>The mail server, as a list of what it was given.</summary>
internal sealed class RecordingMail : IInvitationMailGateway
{
    public List<InvitationEmail> Sent { get; } = [];

    /// <summary>When set, the mail server is down.</summary>
    public bool Down { get; set; }

    public string LinkFor(string token) => $"https://pantrycooks.test/app/households/join#token={token}";

    public Task<bool> SendAsync(InvitationEmail email, CancellationToken cancellationToken)
    {
        if (!Down)
        {
            Sent.Add(email);
        }

        return Task.FromResult(!Down);
    }
}

/// <summary>Recipes, as the shopping read answers: the recipes a test has published, at the count and system asked.</summary>
internal sealed class FakeRecipes : IRecipeShoppingGateway
{
    private readonly Dictionary<Guid, Recipes.Contracts.RecipeShoppingV1> recipes = [];

    /// <summary>What the next read answers instead of a recipe, when set.</summary>
    public RecipeReadStatus? Next { get; set; }

    /// <summary>Every read Household made: the recipe, the count and the system.</summary>
    public List<(Guid RecipeId, int? Servings, string? Units)> Reads { get; } = [];

    public Recipes.Contracts.RecipeShoppingV1 Publish(string title, params Recipes.Contracts.RecipeShoppingLineV1[] lines)
    {
        var recipe = new Recipes.Contracts.RecipeShoppingV1(Guid.NewGuid(), title.ToLowerInvariant().Replace(' ', '-'), title, 4, lines);
        recipes[recipe.RecipeId] = recipe;
        return recipe;
    }

    public void Unpublish(Guid recipeId) => recipes.Remove(recipeId);

    /// <summary>Puts a recipe back as it was: a service that could not be read answering again.</summary>
    public void Restore(Recipes.Contracts.RecipeShoppingV1 recipe) => recipes[recipe.RecipeId] = recipe;

    /// <summary>
    /// A line as Recipes would answer it: its amount's leading figure is its quantity ("480 ml" is 480), and a count is
    /// plain only when the test says so (RP.5.3).
    /// </summary>
    public static Recipes.Contracts.RecipeShoppingLineV1 Line(
        string shown, string? amount = null, string? ingredient = null, bool optional = false, string? unit = null,
        bool plainCount = false, string? countWord = null) =>
        new(Guid.NewGuid(), shown, amount,
            amount is null ? null : new Recipes.Contracts.RecipeShoppingQuantityV1(
                "amount", long.TryParse(amount.Split(' ')[0], out var figure) ? figure : 2, 1, null, null),
            unit, ingredient?.ToLowerInvariant(), ingredient, null, optional, plainCount, countWord);

    /// <summary>What somebody else does while a week is being read: run once, on the next read, then cleared.</summary>
    public Func<Task>? WhileReading { get; set; }

    public async Task<RecipeRead> ReadAsync(Guid recipeId, int? servings, string? units, CancellationToken cancellationToken)
    {
        Reads.Add((recipeId, servings, units));

        if (WhileReading is { } meanwhile)
        {
            WhileReading = null;
            await meanwhile();
        }

        return Next is { } status ? new RecipeRead(status)
            : recipes.TryGetValue(recipeId, out var recipe) ? new RecipeRead(RecipeReadStatus.Found, RecipeShoppingGateway.Map(recipe))
            : new RecipeRead(RecipeReadStatus.NotFound);
    }

    /// <summary>As the real gateway reads a week's planned recipes (RP.5.10): each one, in the order it was asked for.</summary>
    public async Task<IReadOnlyList<RecipeRead>> ReadManyAsync(
        IReadOnlyList<RecipeToRead> recipes, CancellationToken cancellationToken)
    {
        var reads = new List<RecipeRead>();
        foreach (var recipe in recipes)
        {
            reads.Add(await ReadAsync(recipe.RecipeId, recipe.Servings, recipe.Units, cancellationToken));
        }

        return reads;
    }
}

/// <summary>
/// Catalog, as Household's gateway reads it (RP.5.4): its aisles in its own order, and the ingredients a test has put in
/// it, a page at a time.
/// </summary>
internal sealed class FakeCatalog : ICatalogGateway
{
    public List<CatalogAisleUpdate> Aisles { get; } =
    [
        .. new[]
        {
            ("produce", "Produce"), ("meat-seafood", "Meat and seafood"), ("dairy-eggs", "Dairy and eggs"), ("bakery", "Bakery"),
            ("baking", "Baking"), ("spices", "Spices and seasonings"), ("oils-condiments", "Oils, vinegars and condiments"),
            ("canned-jarred", "Canned and jarred"), ("pasta-grains", "Pasta, rice and grains"),
            ("nuts-seeds-dried-fruit", "Nuts, seeds and dried fruit"), ("frozen", "Frozen"), ("beverages", "Beverages"),
            ("other", "Other"),
        }.Select((aisle, position) => new CatalogAisleUpdate(aisle.Item1, aisle.Item2, position)),
    ];

    /// <summary>The ingredients, by key; each a new id at version 1 unless a test says otherwise.</summary>
    public List<CatalogIngredientUpdate> Ingredients { get; } =
    [
        Ingredient("milk", "dairy-eggs"), Ingredient("egg", "dairy-eggs"), Ingredient("flour", "baking"),
        Ingredient("salt", "spices"), Ingredient("chives", "produce"), Ingredient("olive-oil", "oils-condiments"),
    ];

    /// <summary>How many ingredients a page holds, small so a test reads more than one.</summary>
    public int PageSize { get; set; } = 4;

    /// <summary>An active ingredient, named as Catalog would name it: "olive-oil" is "Olive oil" (RP.5.6).</summary>
    public static CatalogIngredientUpdate Ingredient(string key, string? aisle, int version = 1, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), key, "active", null, version, aisle, NameOf(key));

    public static string NameOf(string key) => char.ToUpperInvariant(key[0]) + key[1..].Replace('-', ' ');

    public Task<(IReadOnlyList<CatalogIngredientUpdate> Ingredients, string? Next)> IngredientsAsync(
        string? after, CancellationToken cancellationToken)
    {
        var ordered = Ingredients.OrderBy(ingredient => ingredient.Key, StringComparer.Ordinal).ToList();
        var page = ordered.Where(ingredient => after is null || string.CompareOrdinal(ingredient.Key, after) > 0).Take(PageSize + 1).ToList();
        IReadOnlyList<CatalogIngredientUpdate> found = [.. page.Take(PageSize)];
        return Task.FromResult((found, page.Count > PageSize ? found[^1].Key : null));
    }

    public Task<IReadOnlyList<CatalogAisleUpdate>> AislesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CatalogAisleUpdate>>([.. Aisles]);
}
