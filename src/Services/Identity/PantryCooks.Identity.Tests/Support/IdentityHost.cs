using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;
using PantryCooks.Identity.Domain.Managers.Preferences;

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

    public Task<T> Sessions<T>(Func<ISessionFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ISessionFacade>()));

    /// <summary>The preferences facade, acting for whoever <see cref="Caller"/> currently is.</summary>
    public Task<T> Preferences<T>(Func<IPreferencesFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IPreferencesFacade>()));

    /// <summary>Reads the signed-in account's preferences.</summary>
    public Task<OperationResult<PreferencesServiceModel>> ReadPreferencesAsync(Guid accountId)
    {
        Caller.SignedIn(accountId);
        return Preferences(preferences => preferences.GetOwnPreferencesAsync(CancellationToken.None));
    }

    /// <summary>Saves the signed-in account's preferences.</summary>
    public Task<OperationResult<PreferencesServiceModel>> SavePreferencesAsync(Guid accountId, SavePreferencesViewModel input)
    {
        Caller.SignedIn(accountId);
        return Preferences(preferences => preferences.SaveOwnPreferencesAsync(input, CancellationToken.None));
    }

    /// <summary>The consent facade, acting for whoever <see cref="Caller"/> currently is.</summary>
    public Task<T> Consent<T>(Func<IConsentFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IConsentFacade>()));

    /// <summary>The export and deletion facade, acting for whoever <see cref="Caller"/> currently is.</summary>
    public Task<T> DataRights<T>(Func<IDataRightsFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IDataRightsFacade>()));

    public Task<OperationResult<ConsentServiceModel>> ReadConsentAsync(Guid accountId)
    {
        Caller.SignedIn(accountId);
        return Consent(consent => consent.GetOwnConsentAsync(CancellationToken.None));
    }

    public Task<OperationResult<ConsentServiceModel>> SaveConsentAsync(Guid accountId, SaveConsentViewModel input)
    {
        Caller.SignedIn(accountId);
        return Consent(consent => consent.SaveOwnConsentAsync(input, CancellationToken.None));
    }

    public Task<OperationResult<AccountExportServiceModel>> RequestExportAsync(Guid accountId)
    {
        Caller.SignedIn(accountId);
        return DataRights(dataRights => dataRights.RequestOwnExportAsync(CancellationToken.None));
    }

    public Task<OperationResult<AccountExportServiceModel>> ReadExportAsync(Guid accountId, string exportId)
    {
        Caller.SignedIn(accountId);
        return DataRights(dataRights => dataRights.GetOwnExportAsync(exportId, CancellationToken.None));
    }

    public Task<OperationResult<AccountExportArchiveServiceModel>> DownloadExportAsync(Guid accountId, string exportId)
    {
        Caller.SignedIn(accountId);
        return DataRights(dataRights => dataRights.DownloadOwnExportAsync(exportId, CancellationToken.None));
    }

    public Task<OperationResult<AccountDeletedServiceModel>> DeleteAccountAsync(Guid accountId, string? password = Password)
    {
        Caller.SignedIn(accountId);
        return DataRights(dataRights =>
            dataRights.DeleteOwnAccountAsync(new DeleteAccountViewModel(password), CancellationToken.None));
    }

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
