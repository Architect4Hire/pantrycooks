using PantryCooks.BuildingBlocks.Results;

namespace PantryCooks.BuildingBlocks.Audit;

/// <summary>What a reader asked the log for. Every part is optional; none of it is an owner key.</summary>
/// <param name="Action">One declared action's name, e.g. <c>recipes.recipe.published</c>.</param>
/// <param name="Subject">One subject kind, e.g. <c>recipe</c>.</param>
/// <param name="SubjectId">One record's id: every action taken on that one thing.</param>
/// <param name="Actor">One account's actions. An account the deletion has cleared is no longer found by it.</param>
/// <param name="From">The earliest action to answer, inclusive.</param>
/// <param name="To">The latest, exclusive.</param>
/// <param name="Cursor">The <c>nextCursor</c> of the page before.</param>
/// <param name="Limit">How many rows to answer, up to <see cref="AdminAuditPolicy.MaxPageSize"/>.</param>
public sealed record AdminAuditQuery(
    string? Action = null,
    string? Subject = null,
    Guid? SubjectId = null,
    Guid? Actor = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Cursor = null,
    int? Limit = null);

/// <summary>
/// One recorded action as the read view answers it (RP.3.1). The actor is an opaque account id and never a name or
/// an address: no service but Identity may hold those (<c>.claude/rules/tenancy.md</c>).
/// </summary>
public sealed record AdminAuditEntryServiceModel(
    Guid Id,
    string Action,
    string Service,
    string Subject,
    Guid? SubjectId,
    string? SubjectKey,
    Guid? ActorAccountId,
    string ActorRole,
    string? Reason,
    string? FromState,
    string? ToState,
    string CorrelationId,
    DateTimeOffset At);

/// <summary>One page of the log, newest first.</summary>
public sealed record AdminAuditPageServiceModel(
    IReadOnlyList<AdminAuditEntryServiceModel> Items, string? NextCursor);

/// <summary>The audit log's stable error codes (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class AdminAuditErrorCodes
{
    /// <summary>An action or subject the catalogue does not declare, a range that ends before it starts, or a cursor that is not one.</summary>
    public const string QueryInvalid = "admin.audit.invalid";
}

/// <summary>
/// The admin audit log's read view (RP.3.1, AD-09): the application boundary a service's audit controller calls, as
/// a facade is (<c>.claude/rules/backend.md</c>). It answers only the calling service's own rows, inside its own
/// schema — no read crosses one, so an administrator's page reads each service it wants from the browser.
/// </summary>
public interface IAdminAuditFacade
{
    Task<OperationResult<AdminAuditPageServiceModel>> ReadAsync(AdminAuditQuery query, CancellationToken cancellationToken);
}
