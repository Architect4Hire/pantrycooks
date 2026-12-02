using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// The consent record as one read and one append. The table is append-only, so a save is a single insert of the
/// decisions that changed and needs no transaction of its own; nothing else is written with it, and no event is
/// published (see <c>ConsentBusiness</c>).
/// </summary>
internal interface IConsentDataLayer
{
    /// <summary>
    /// The account's latest decision per purpose, or null when the account itself is gone. An empty list means
    /// an account that has answered nothing, which reads as a refusal of everything.
    /// </summary>
    Task<IReadOnlyList<AccountConsentDecision>?> ReadAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Appends the decisions that changed and returns the account's state afterwards.</summary>
    Task<IReadOnlyList<AccountConsentDecision>?> AppendAsync(
        Guid accountId, IReadOnlyList<AccountConsentDecision> changes, CancellationToken cancellationToken);
}

internal sealed class ConsentDataLayer(IConsentRepository consent) : IConsentDataLayer
{
    public async Task<IReadOnlyList<AccountConsentDecision>?> ReadAsync(Guid accountId, CancellationToken cancellationToken) =>
        await consent.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false)
            ? await consent.LatestAsync(accountId, cancellationToken).ConfigureAwait(false)
            : null;

    public async Task<IReadOnlyList<AccountConsentDecision>?> AppendAsync(
        Guid accountId, IReadOnlyList<AccountConsentDecision> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);

        if (!await consent.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        await consent.AppendAsync(changes, cancellationToken).ConfigureAwait(false);
        return await consent.LatestAsync(accountId, cancellationToken).ConfigureAwait(false);
    }
}
