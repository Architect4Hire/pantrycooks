using System.Diagnostics.CodeAnalysis;

namespace PantryCooks.Identity.Contracts;

/// <summary>
/// The account's identifier outside PantryCooks: the Pantry family subject (PF-01, recorded in
/// <c>docs/architecture-decisions/rp-0-6-pantry-family-identity.md</c>, PC-39 to PC-42).
/// </summary>
/// <remarks>
/// <para>
/// PF-01 asks for a stable external account id reserved now, so linking an account to its PantryPress or
/// CreatorPantry counterpart later needs no migration. The owner chose to reserve the account's own
/// <c>AccountId</c> rather than a second column (PC-40), so this type adds no state: it fixes the **form** the id
/// takes when it leaves the product, and names the invariants a link will rest on.
/// </para>
/// <para>
/// The three products write their subjects differently — PantryPress keys accounts by <see cref="Guid"/>,
/// CreatorPantry by a <c>Guid.ToString()</c> in an <c>nvarchar(450)</c> column — so a family link carries the
/// subject as text. <see cref="Subject"/> is the one spelling PantryCooks offers, and
/// <see cref="TryParseSubject"/> accepts that spelling alone, so two products cannot agree on an account while
/// disagreeing on its id.
/// </para>
/// <para>
/// No subject reaches another product yet: nothing calls this outside its own tests, there is no link record, and a
/// link is the next decision record's to design (PC-39). <c>.claude/rules/auth.md</c> still forbids an OIDC server,
/// OAuth clients and reading another product's tables. Note that the id itself is **not** secret inside the
/// platform — the gateway's session ticket and every user token's <c>sub</c> already carry it (PC-42); what this
/// type governs is the one spelling it takes when it is written for a sibling.
/// </para>
/// </remarks>
public static class PantryFamilyAccount
{
    /// <summary>
    /// PantryCooks' name among its siblings, so a link record says which product a subject belongs to. A subject is
    /// only ever unique within its product: the same <see cref="Guid"/> could exist in PantryPress by chance.
    /// </summary>
    public const string ProductName = "pantrycooks";

    /// <summary>
    /// How an account id is written outside PantryCooks: the plain hyphenated lowercase form, which is what
    /// <see cref="Guid"/>'s <c>D</c> format produces and what CreatorPantry already stores.
    /// </summary>
    public const string SubjectFormat = "D";

    /// <summary>
    /// The account's subject: its id in <see cref="SubjectFormat"/>. Stable for the life of the account — the id is
    /// assigned once at registration, is never reissued, and no confirmation, reset or password change moves it
    /// (PC-41).
    /// </summary>
    /// <param name="accountId">The account's own id, from the session or from Identity; never from a request.</param>
    public static string Subject(Guid accountId) => accountId.ToString(SubjectFormat);

    /// <summary>
    /// Reads a subject this product wrote. Accepted only if it is spelled exactly as <see cref="Subject"/> writes it,
    /// letter case aside: the braced, parenthesised and undashed spellings of the same <see cref="Guid"/> are refused,
    /// and so is padding, which <see cref="Guid.TryParseExact(string, string, out Guid)"/> would otherwise allow. A
    /// link is therefore never recorded against an id in a form PantryCooks does not issue.
    /// </summary>
    /// <returns><see langword="true"/> and the account id, or <see langword="false"/> and <see cref="Guid.Empty"/>.</returns>
    public static bool TryParseSubject([NotNullWhen(true)] string? subject, out Guid accountId)
    {
        // The round trip is the rule, rather than a list of the shapes to refuse: whatever the parser tolerates,
        // only what this product would have written gets through.
        if (Guid.TryParseExact(subject, SubjectFormat, out accountId)
            && accountId != Guid.Empty
            && string.Equals(Subject(accountId), subject, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        accountId = Guid.Empty;
        return false;
    }
}
