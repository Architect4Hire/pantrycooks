using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Business;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Facade;

/// <summary>
/// The preferences routes' boundary (<c>/api/v1/me/preferences</c>). Every operation acts for the session's account,
/// read from the gateway's user token and never from the request (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
public interface IPreferencesFacade
{
    Task<OperationResult<PreferencesServiceModel>> GetOwnAsync(CancellationToken cancellationToken);

    Task<OperationResult<PreferencesServiceModel>> SaveOwnAsync(SavePreferencesViewModel input, CancellationToken cancellationToken);

    PreferenceChoicesServiceModel Choices();
}

internal sealed class PreferencesFacade(IPreferencesBusiness business, ICurrentCaller caller) : IPreferencesFacade
{
    public async Task<OperationResult<PreferencesServiceModel>> GetOwnAsync(CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await business.GetAsync(accountId, cancellationToken).ConfigureAwait(false)
            : NotFound();

    public async Task<OperationResult<PreferencesServiceModel>> SaveOwnAsync(
        SavePreferencesViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await business.SaveAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : NotFound();

    public PreferenceChoicesServiceModel Choices() => business.Choices();

    /// <summary>Only a person acts on their own preferences: a user token, never a service acting for one.</summary>
    private Guid? CallerAccount() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    private static OperationError NotFound() => OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");
}
