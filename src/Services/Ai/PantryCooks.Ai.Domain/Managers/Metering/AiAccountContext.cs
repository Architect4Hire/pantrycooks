using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.Ai.Domain.Managers;

/// <summary>
/// The account the AI service is acting for right now, which is what every row in the <c>ai</c> schema is filtered to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this exists rather than the context reading <c>ICurrentCaller</c> directly.</b> Almost nothing in this
/// service is done by an account's own request: a task arrives as a command on a queue and is run by a worker, which
/// acts as the service and has no account of its own, so a context filtered on the caller's account would answer
/// nothing and no run could read or write anything. The alternatives were to drop the query filter — and defend
/// account isolation by convention in every method — or to step around it on every write, which is what
/// <c>.claude/rules/tenancy.md</c> allows only for erasure and a queue claim.
/// </para>
/// <para>
/// So a handler <b>declares</b> which account it is acting for, from the revalidated message, before it reads
/// anything (<c>.claude/rules/messaging.md</c>, "Consuming"). The filter and the write guard stay on throughout, and
/// a layer that forgets to declare one gets no rows rather than everybody's.
/// </para>
/// <para>
/// It cannot be used to act as somebody else: a request that arrived with a user token may only act for that token's
/// own account, and <see cref="ActFor"/> throws otherwise. An account id is still never taken from a body, a query
/// string or a model's argument (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// </remarks>
public interface IAiAccountContext
{
    /// <summary>The account in force: the one declared, or the session's, or none.</summary>
    Guid? AccountId { get; }

    /// <summary>
    /// Acts for <paramref name="accountId"/> until the returned scope is disposed.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A user's own request tried to act for a different account, or a scope was opened inside another.
    /// </exception>
    IDisposable ActFor(Guid accountId);
}

/// <inheritdoc cref="IAiAccountContext"/>
internal sealed class AiAccountContext(ICurrentCaller caller) : IAiAccountContext
{
    private Guid? declared;

    public Guid? AccountId => declared ?? FromCaller;

    private Guid? FromCaller => Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    public IDisposable ActFor(Guid accountId)
    {
        if (accountId == Guid.Empty)
        {
            throw new InvalidOperationException("An AI run acts for a resolved account, never for an empty id.");
        }

        if (declared is not null)
        {
            // Nesting would make "which account is this scope for?" depend on where in the call stack you ask, which
            // is exactly the ambiguity a filter cannot survive.
            throw new InvalidOperationException(
                $"This scope is already acting for an account; it cannot also act for {accountId}.");
        }

        if (caller.IsUser && FromCaller is { } session && session != accountId)
        {
            // A request that arrived as a person may only ever act as that person. A service token carrying an
            // on-behalf-of account is the same account by construction; a worker's token carries none at all.
            throw new InvalidOperationException(
                "A signed-in request may not act for another account. The account comes from the session only.");
        }

        declared = accountId;
        return new Scope(this);
    }

    private sealed class Scope(AiAccountContext context) : IDisposable
    {
        public void Dispose() => context.declared = null;
    }
}
