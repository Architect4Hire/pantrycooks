using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Business;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Facade;

/// <summary>
/// The preferences routes' boundary (<c>/api/v1/me/preferences</c>). The account comes from the session's token
/// and from nowhere else — not a body, not a query string, not a header
/// (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
public interface IPreferencesFacade
{
    Task<OperationResult<PreferencesServiceModel>> GetOwnPreferencesAsync(CancellationToken cancellationToken);

    Task<OperationResult<PreferencesServiceModel>> SaveOwnPreferencesAsync(
        SavePreferencesViewModel input, CancellationToken cancellationToken);
}

internal sealed class PreferencesFacade(IPreferencesBusiness business, ICurrentCaller caller) : IPreferencesFacade
{
    public async Task<OperationResult<PreferencesServiceModel>> GetOwnPreferencesAsync(CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await business.GetAsync(accountId, cancellationToken).ConfigureAwait(false)
            : NotFound();

    public async Task<OperationResult<PreferencesServiceModel>> SaveOwnPreferencesAsync(
        SavePreferencesViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await business.SaveAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : NotFound();

    /// <summary>The session's account. A user token always carries one; anything else is answered as not found.</summary>
    private Guid? CallerAccount() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    private static OperationError NotFound() =>
        OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");
}
