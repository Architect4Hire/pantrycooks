namespace PantryCooks.BuildingBlocks.Audit;

/// <summary>
/// The limits of an audited action and of what one row may hold (RP.3.1, AD-09). Shared by the catalogue, the
/// recorder and the table, so a stored row can never be larger or looser than what is declared here.
/// </summary>
public static class AdminAuditPolicy
{
    /// <summary><c>&lt;service&gt;.&lt;subject&gt;.&lt;verb&gt;</c>.</summary>
    public const int ActionMaxLength = 80;

    public const int ServiceMaxLength = 64;

    public const int SubjectTypeMaxLength = 40;

    /// <summary>The subject as a person reads it: a slug, an ingredient key, a tag's key.</summary>
    public const int SubjectKeyMaxLength = 200;

    public const int ActorRoleMaxLength = 64;

    /// <summary>A state word on either side of the action: <c>draft</c>, <c>published</c>, <c>contains</c>.</summary>
    public const int StateMaxLength = 60;

    /// <summary>A reason is a sentence or two, as a tag override's already is.</summary>
    public const int ReasonMaxLength = 500;

    /// <summary>How many rows one page of the read view answers, and the most it will answer.</summary>
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;
}

/// <summary>
/// An action the catalogue does not declare, a subject it was given nothing to name, a missing reason, or an actor
/// whose role the action does not allow (RP.3.1). A programming error at the call site, not a runtime condition: it
/// is thrown before anything is written, and <c>AdminAuditContractTests</c> proves each refusal.
/// </summary>
/// <remarks>
/// Unlike a dropped analytics row, an audit row is never approximate: there is no buffer and nothing is lost. A
/// service that cannot record what it just did does not get to do it, because the row and the change are one
/// transaction.
/// </remarks>
public sealed class AdminAuditContractException(string message) : InvalidOperationException(message);
