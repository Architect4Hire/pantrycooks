using Microsoft.EntityFrameworkCore;

namespace PantryCooks.BuildingBlocks.Persistence.Audit;

/// <summary>
/// The audit log's table, as a service's account-data list names it (RP.0.8, PC-52). Every service's context maps it,
/// so every service's list spreads these entries beside <c>TransportDataErasure.Tables</c> and
/// <c>AnalyticsDataErasure.Tables</c>.
/// </summary>
/// <remarks>
/// A service that records no admin action has no rows, and a service that records them joins the deletion workflow
/// in the change that gives it its first one (<c>.claude/rules/tenancy.md</c>, "Ownership across services"): Catalog
/// did so in RP.3.1 itself.
/// </remarks>
public static class AdminAuditDataErasure
{
    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("AdminAuditEntries", AccountErasure.Anonymize,
            "An admin or moderator action this service recorded (RP.3.1, AD-09): what was done, to what, in which "
            + "role, why, and when. The record stays, as an audit does, and the deletion clears whom it names — the "
            + "one change the append-only trigger allows.")
        {
            NotExportedBecause =
                "Actions the account took as staff, not something the person gave or made: what it did to other "
                + "people's content and to platform reference data. Exporting it would hand one moderator a copy of "
                + "their decisions about everyone else's recipes.",
        },
    ];

    /// <summary>Clears the actor from every action <paramref name="accountId"/> took, and keeps the actions.</summary>
    /// <returns>How many rows lost their actor.</returns>
    public static Task<int> EraseAccountAsync(ServiceDbContext context, Guid accountId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.AdminAuditEntries
            .Where(row => row.ActorAccountId == accountId)
            .ExecuteUpdateAsync(row => row.SetProperty(entry => entry.ActorAccountId, (Guid?)null), cancellationToken);
    }
}
