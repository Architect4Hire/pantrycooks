using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Persistence.Audit;

/// <summary>
/// Writes a declared action to the service's own <c>AdminAuditEntries</c> through the request's context, so the
/// record commits with the change it describes (RP.3.1, AD-09). Nothing is sent, buffered or dropped.
/// </summary>
internal sealed class AdminAuditRecorder(
    ServiceDbContext context,
    ICurrentCaller caller,
    IClock clock,
    IMessageCorrelation correlation,
    IOptions<ServicePersistenceOptions> service) : IAdminAuditLog
{
    public void Record(AdminAuditEntryDraft entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var (action, subject, reason, from, to) = entry;
        ArgumentNullException.ThrowIfNull(subject);

        var declared = AdminAuditActions.Of(action)
            ?? throw new AdminAuditContractException(
                $"{action} is not a declared admin action. Declare it in AdminAuditActions, in this change.");

        var recording = service.Value.ServiceName;
        if (!string.Equals(declared.Service, recording, StringComparison.OrdinalIgnoreCase))
        {
            throw new AdminAuditContractException(
                $"{declared.Name} belongs to {declared.Service}; {recording} cannot record it.");
        }

        if (subject.Id is null && string.IsNullOrWhiteSpace(subject.Key))
        {
            throw new AdminAuditContractException($"{declared.Name} must name what it was done to.");
        }

        var words = Trimmed(reason);
        if (declared.RequiresReason && words is null)
        {
            throw new AdminAuditContractException($"{declared.Name} requires a reason.");
        }

        Bounded(declared, "reason", words, AdminAuditPolicy.ReasonMaxLength);
        Bounded(declared, "subject key", subject.Key, AdminAuditPolicy.SubjectKeyMaxLength);
        Bounded(declared, "from", from, AdminAuditPolicy.StateMaxLength);
        Bounded(declared, "to", to, AdminAuditPolicy.StateMaxLength);

        // Who acted comes from the gateway's token and nowhere else.
        string role;
        Guid? actor = null;

        if (caller.IsUser)
        {
            // A route whose [Authorize] let a user through that the action does not allow is a defect in that route:
            // the log refuses rather than writing a role down as fact.
            role = declared.Roles.FirstOrDefault(caller.PlatformRoles.Contains)
                ?? throw new AdminAuditContractException(
                    $"{declared.Name} is {string.Join(" or ", declared.Roles)}'s; this caller holds "
                    + (caller.PlatformRoles.Count == 0 ? "no platform role." : string.Join(", ", caller.PlatformRoles) + "."));

            actor = Guid.TryParse(caller.AccountId, out var account)
                ? account
                : throw new AdminAuditContractException(
                    $"{declared.Name} names a session whose account is not an account id.");
        }
        else
        {
            // Nobody was asking: the service itself, in a background job of its own — a development library seeding
            // itself, a sweep. Recorded as the service, never refused, because the change is happening either way and
            // a log that threw here would stop it.
            role = AdminAuditActions.ServiceActor(caller.ServiceName ?? recording);
        }

        var at = clock.UtcNow;
        context.AdminAuditEntries.Add(new AdminAuditEntryRow
        {
            Id = Guid.CreateVersion7(at),
            Action = declared.Name,
            Service = declared.Service,
            Subject = declared.Subject,
            SubjectId = subject.Id,
            SubjectKey = Trimmed(subject.Key),
            ActorAccountId = actor,
            ActorRole = role,
            Reason = words,
            FromState = Trimmed(from),
            ToState = Trimmed(to),
            CorrelationId = Truncate(correlation.CorrelationId, Outbox.OutboxPolicy.CorrelationIdMaxLength),
            At = at,
        });
    }

    public void Forget()
    {
        foreach (var added in context.ChangeTracker.Entries<AdminAuditEntryRow>()
            .Where(entry => entry.State is EntityState.Added)
            .ToList())
        {
            added.State = EntityState.Detached;
        }
    }

    private static void Bounded(AdminAuditAction action, string part, string? value, int limit)
    {
        if (value is not null && value.Length > limit)
        {
            throw new AdminAuditContractException(
                $"{action.Name}'s {part} is {value.Length} characters; the log holds {limit}.");
        }
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Truncate(string value, int length) => value.Length > length ? value[..length] : value;
}
