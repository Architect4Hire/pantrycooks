using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;

namespace PantryCooks.Identity.Tests.Support;

/// <summary>
/// The Identity domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>), with email recorded instead of
/// sent and the caller set by the test. Each test runs its request in a fresh scope, as the service would.
/// </summary>
public sealed class IdentityHost : IAsyncDisposable
{
    public const string Password = "correct horse battery";

    private IdentityHost(ServiceTestHost<IdentityDbContext> host, RecordingAccountMessages messages, TestCaller caller)
    {
        Host = host;
        Messages = messages;
        Caller = caller;
    }

    public ServiceTestHost<IdentityDbContext> Host { get; }

    public RecordingAccountMessages Messages { get; }

    public TestCaller Caller { get; }

    public static async Task<IdentityHost> CreateAsync()
    {
        var messages = new RecordingAccountMessages();
        var caller = new TestCaller();

        var host = await ServiceTestHost<IdentityDbContext>.CreateAsync(IdentityDomain.ServiceName, services =>
        {
            IdentityDomain.AddAccounts(services);
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddSingleton<IAccountMessageGateway>(messages);
            services.AddSingleton<ICurrentCaller>(caller);
        });

        return new IdentityHost(host, messages, caller);
    }

    public Task<T> Accounts<T>(Func<IAccountFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IAccountFacade>()));

    public Task<T> Preferences<T>(Func<IPreferencesFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IPreferencesFacade>()));

    public Task<T> Consent<T>(Func<IConsentFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IConsentFacade>()));

    /// <summary>
    /// Records a participating service's answer to a deletion, as Identity's handler for that service's
    /// <c>AccountDataErased</c> does (PC-53). True when the answer completed the deletion.
    /// </summary>
    public Task<bool> ErasureAnsweredAsync(string accountId, string service) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IAccountDeletionFacade>()
            .RecordErasureAnswerAsync(accountId, service, CancellationToken.None));

    public Task<T> DataRights<T>(Func<IDataRightsFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IDataRightsFacade>()));

    /// <summary>The signed-in caller answers one purpose, as the page would, under its current wording.</summary>
    public Task<OperationResult<ConsentServiceModel>> DecideAsync(string purpose, bool granted, string source = ConsentPurposes.FromSettings) =>
        Consent(consent => consent.RecordOwnAsync(
            new RecordConsentViewModel(source, [new ConsentDecisionViewModel(purpose, ConsentPurposes.Find(purpose)!.Version, granted)]),
            CancellationToken.None));

    /// <summary>Signs <paramref name="accountId"/> in and agrees to keeping its diets and allergens (RP.0.8).</summary>
    public async Task SignedInAgreeingAsync(Guid accountId)
    {
        Caller.SignedIn(accountId);
        Assert.True((await DecideAsync(ConsentPurposes.SensitivePreferences, true, ConsentPurposes.FromPreferences)).Succeeded);
    }

    public Task<T> Sessions<T>(Func<ISessionFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ISessionFacade>()));

    public Task<OperationResult<AccountRequestAcceptedServiceModel>> RegisterAsync(string email, string password = Password, string name = "Sam") =>
        Accounts(accounts => accounts.RegisterAsync(new RegisterAccountViewModel(email, password, name), CancellationToken.None));

    public Task<OperationResult<AccountChangeServiceModel>> ConfirmAsync(string email, string? token = null) =>
        Accounts(accounts => accounts.ConfirmEmailAsync(
            new ConfirmEmailViewModel(email, token ?? Messages.Last(AccountMessageKind.EmailConfirmation, email).Token), CancellationToken.None));

    /// <summary>A confirmed account, ready to sign in.</summary>
    public async Task<Guid> ConfirmedAccountAsync(string email, string password = Password, string name = "Sam")
    {
        Assert.True((await RegisterAsync(email, password, name)).Succeeded);
        Assert.True((await ConfirmAsync(email)).Succeeded);
        return Messages.Last(AccountMessageKind.EmailConfirmation, email).AccountId;
    }

    /// <summary>A password check as the gateway makes it.</summary>
    public Task<OperationResult<SessionAccount>> SignInAsync(string email, string password = Password)
    {
        Caller.Service(IdentityService.SessionCaller);
        return Sessions(sessions => sessions.VerifyCredentialsAsync(new VerifyCredentialsRequest(email, password), CancellationToken.None));
    }

    /// <summary>A session check as the gateway makes it.</summary>
    public Task<OperationResult<SessionAccount>> ValidateAsync(SessionAccount session)
    {
        Caller.Service(IdentityService.SessionCaller);
        return Sessions(sessions => sessions.ValidateSessionAsync(
            new ValidateSessionRequest(session.AccountId, session.SecurityStamp), CancellationToken.None));
    }

    /// <summary>
    /// Records a funnel event for <paramref name="accountId"/> and writes it, as a service that records one would
    /// (RP.0.11). Identity records none of its own; this is how its own table gets a row to erase and to count.
    /// </summary>
    public async Task RecordFunnelEventAsync(Guid accountId, bool consented = true)
    {
        Caller.SignedIn(accountId, consented);
        await Host.InScopeAsync(provider =>
        {
            provider.GetRequiredService<IAnalyticsLog>().Record(AnalyticsEventNames.RecipeViewed, fields => fields
                .Id("recipeId", Guid.NewGuid())
                .Choice("surface", AnalyticsSurfaces.RecipePage));
            return Task.CompletedTask;
        });

        Assert.Equal(1, await Host.WriteAnalyticsAsync());
        Caller.SignedIn(accountId);
    }

    /// <summary>Gives an account a platform role directly, as an administrator's tool will.</summary>
    public Task GrantRoleAsync(Guid accountId, string role) =>
        Host.InScopeAsync(async provider =>
        {
            var users = provider.GetRequiredService<UserManager<Account>>();
            var account = await users.FindByIdAsync(accountId.ToString());
            Assert.True((await users.AddToRoleAsync(account!, role)).Succeeded);
        });

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
