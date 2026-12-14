namespace PantryCooks.BuildingBlocks.Audit;

/// <summary>The thing an audited action was taken on: the server's id for it, and the key a person reads it by.</summary>
/// <param name="Id">The record's id, where it has one.</param>
/// <param name="Key">
/// What a person calls it — a recipe's slug, an ingredient's key, a tag's key — so a row still says what it was
/// about after the record itself is gone. Never a title a user typed and never anything personal.
/// </param>
public sealed record AdminAuditSubject(Guid? Id, string? Key)
{
    public static AdminAuditSubject Of(Guid id, string? key = null) => new(id, key);

    public static AdminAuditSubject Keyed(string key) => new(null, key);
}

/// <summary>
/// One action about to be taken, as the layer that decided it describes it (RP.3.1). Built by a Business, which
/// knows what the request means, and handed to the DataLayer, which records it inside the transaction that writes
/// the change — the same division as an integration event, and for the same reason.
/// </summary>
/// <param name="Action">A constant of <see cref="AdminAuditActions"/>.</param>
/// <param name="Subject">What it was done to.</param>
/// <param name="Reason">
/// Why, in the actor's own words, where the action declares one is required. Words a moderator typed, never a prompt
/// body, a provider response or anything personal.
/// </param>
/// <param name="From">The state a reader saw before the action, where the action changes one.</param>
/// <param name="To">The state after it.</param>
public sealed record AdminAuditEntryDraft(
    string Action, AdminAuditSubject Subject, string? Reason = null, string? From = null, string? To = null);

/// <summary>
/// Records one admin or moderator action (RP.3.1, AD-09). It adds a row to the service's own
/// <c>AdminAuditEntries</c> through the request's <c>DbContext</c>, so the record commits — or rolls back — with the
/// change it describes, in the same <c>SaveChanges</c> or transaction.
/// </summary>
/// <remarks>
/// <para>
/// <b>Called from a DataLayer</b>, immediately before the write, and inside the transaction if there is one — as
/// <c>IOutbox</c> is, and for the same reason. A DataLayer that opens a transaction clears the change tracker first,
/// so a row added before that call is thrown away; and a row added after a refusal would be a record of something
/// that never happened. What to record is a Business's decision, carried down as an
/// <see cref="AdminAuditEntryDraft"/>.
/// </para>
/// <para>
/// <b>The actor is not the caller's to give.</b> Who acted is read from the gateway-signed token
/// (<c>ICurrentCaller</c>) and nothing else — never a body, a query string or a header
/// (<c>.claude/rules/tenancy.md</c>, "Resolution"). No overload takes an account. A user's action is recorded in the
/// role the token carries, and an action with no session behind it — a background job of the service's own — as
/// <c>service:&lt;name&gt;</c> with no account.
/// </para>
/// <para>
/// Nothing here is buffered and nothing is dropped: an audit row is written or the action is not taken. A row, once
/// committed, can never be changed or deleted — the database refuses it (<c>AdminAuditAppendOnly</c>) — except to
/// lose its actor when that account is deleted.
/// </para>
/// </remarks>
public interface IAdminAuditLog
{
    /// <summary>Records <paramref name="entry"/>. Visible to the read view once the caller commits.</summary>
    /// <exception cref="AdminAuditContractException">
    /// The catalogue does not declare the action; the action belongs to another service; the subject names nothing;
    /// a required reason is missing; a word is longer than its column; or the caller is a user holding none of the
    /// action's roles.
    /// </exception>
    void Record(AdminAuditEntryDraft entry);

    /// <summary>
    /// Takes back every row recorded through this log that has not been saved yet, for a write that was refused
    /// inside a transaction the caller did not open — a consumer host's, which commits the handler's inbox row in it
    /// (RP.3.2, PC-266).
    /// </summary>
    /// <remarks>
    /// A DataLayer that opens its own transaction never needs this: it rolls back and clears the change tracker, and
    /// the row goes with the change. This is for the one case where neither is the caller's to do. It is never a way
    /// to unrecord something that happened: a committed row can never be changed or deleted
    /// (<c>AdminAuditAppendOnly</c>).
    /// </remarks>
    void Forget();
}
