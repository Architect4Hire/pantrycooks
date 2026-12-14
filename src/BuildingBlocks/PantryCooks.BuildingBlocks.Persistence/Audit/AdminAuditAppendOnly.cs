using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace PantryCooks.BuildingBlocks.Persistence.Audit;

/// <summary>
/// What makes the admin audit log append-only <b>at the database</b> (RP.3.1, AD-09): a trigger on
/// <c>&lt;schema&gt;.AdminAuditEntries</c> that refuses every delete, and every update but the one an account's
/// deletion needs — clearing the actor.
/// </summary>
/// <remarks>
/// <para>
/// A guard in application code is not enough: it protects only the paths that go through it, and the whole point of
/// an audit log is that nothing — a stray repository, a migration, a hand-typed statement — can rewrite what a
/// person did. The trigger compares every other column between the old row and the new one, so it does not depend
/// on which columns a statement happened to name.
/// </para>
/// <para>
/// Each service's migration calls <see cref="CreateSqlServer"/> for its own schema; the services' tests, which run
/// on SQLite through <c>EnsureCreated</c>, get the same refusal from <see cref="CreateSqliteAsync"/>, so a test
/// proving a row cannot be changed is proving it against a real database rather than against the interceptor.
/// </para>
/// </remarks>
public static class AdminAuditAppendOnly
{
    public const string TriggerName = "TR_AdminAuditEntries_AppendOnly";

    private const string DeleteRefused = "The admin audit log is append-only: a row cannot be deleted.";

    private const string UpdateRefused =
        "The admin audit log is append-only: a row can only ever lose its actor.";

    /// <summary>The trigger, for a migration of the service that owns <paramref name="schema"/>.</summary>
    public static string CreateSqlServer(string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        return $"""
            CREATE TRIGGER [{schema}].[{TriggerName}]
            ON [{schema}].[AdminAuditEntries]
            INSTEAD OF UPDATE, DELETE
            AS
            BEGIN
                SET NOCOUNT ON;

                -- A delete has old rows and no new ones. A statement that matched nothing has neither, and did
                -- nothing worth refusing: an account with no recorded action is erased without an error.
                IF NOT EXISTS (SELECT 1 FROM inserted)
                BEGIN
                    IF EXISTS (SELECT 1 FROM deleted)
                    BEGIN
                        THROW 50901, N'{DeleteRefused}', 1;
                    END

                    RETURN;
                END

                IF EXISTS (
                    SELECT 1
                    FROM inserted AS i
                    INNER JOIN deleted AS d ON d.[Id] = i.[Id]
                    WHERE i.[ActorAccountId] IS NOT NULL
                        OR i.[Action] <> d.[Action]
                        OR i.[Service] <> d.[Service]
                        OR i.[Subject] <> d.[Subject]
                        OR i.[ActorRole] <> d.[ActorRole]
                        OR i.[CorrelationId] <> d.[CorrelationId]
                        OR i.[At] <> d.[At]
                        OR EXISTS (SELECT i.[SubjectId], i.[SubjectKey], i.[Reason], i.[FromState], i.[ToState]
                                   EXCEPT
                                   SELECT d.[SubjectId], d.[SubjectKey], d.[Reason], d.[FromState], d.[ToState])
                )
                BEGIN
                    THROW 50902, N'{UpdateRefused}', 1;
                END

                UPDATE target
                SET [ActorAccountId] = NULL
                FROM [{schema}].[AdminAuditEntries] AS target
                INNER JOIN inserted AS i ON i.[Id] = target.[Id];
            END
            """;
    }

    /// <summary>Takes it off again, for a migration rolled back.</summary>
    public static string DropSqlServer(string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        return $"DROP TRIGGER [{schema}].[{TriggerName}];";
    }

    /// <summary>
    /// The same two refusals on SQLite, for a test host that created its tables with <c>EnsureCreated</c> (which
    /// runs no migration, and so creates no trigger). SQLite has no schemas, so the table is named plainly.
    /// </summary>
    public static async Task CreateSqliteAsync(DbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        await context.Database.ExecuteSqlRawAsync(
            $"""
            CREATE TRIGGER IF NOT EXISTS "{TriggerName}_Delete"
            BEFORE DELETE ON "AdminAuditEntries"
            BEGIN
                SELECT RAISE(ABORT, '{DeleteRefused}');
            END;
            """, cancellationToken).ConfigureAwait(false);

        await context.Database.ExecuteSqlRawAsync(
            $"""
            CREATE TRIGGER IF NOT EXISTS "{TriggerName}"
            BEFORE UPDATE ON "AdminAuditEntries"
            WHEN NEW."ActorAccountId" IS NOT NULL
                OR NEW."Id" IS NOT OLD."Id"
                OR NEW."Action" IS NOT OLD."Action"
                OR NEW."Service" IS NOT OLD."Service"
                OR NEW."Subject" IS NOT OLD."Subject"
                OR NEW."SubjectId" IS NOT OLD."SubjectId"
                OR NEW."SubjectKey" IS NOT OLD."SubjectKey"
                OR NEW."ActorRole" IS NOT OLD."ActorRole"
                OR NEW."Reason" IS NOT OLD."Reason"
                OR NEW."FromState" IS NOT OLD."FromState"
                OR NEW."ToState" IS NOT OLD."ToState"
                OR NEW."CorrelationId" IS NOT OLD."CorrelationId"
                OR NEW."At" IS NOT OLD."At"
            BEGIN
                SELECT RAISE(ABORT, '{UpdateRefused}');
            END;
            """, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// The same rule one layer up, where it can name the offender: a tracked audit row marked modified or deleted is a
/// defect in the code that did it, so it is refused before a statement is sent (RP.3.1).
/// </summary>
/// <remarks>
/// The database's trigger is what guarantees the log; this is what tells a developer which entity and which property
/// they tried to change, instead of a SQL error from a trigger. Both exist on purpose.
/// </remarks>
internal sealed class AdminAuditAppendOnlyInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Refuse(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Refuse(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Refuse(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<AdminAuditEntryRow>())
        {
            if (entry.State is EntityState.Deleted)
            {
                throw new AdminAuditAppendOnlyException(
                    "The admin audit log is append-only: a recorded action cannot be deleted.");
            }

            if (entry.State is EntityState.Modified)
            {
                var changed = entry.Properties
                    .Where(property => property.IsModified)
                    .Select(property => property.Metadata.Name)
                    .ToList();

                // The one change there is: an account's deletion clearing whom the action names.
                if (changed is not [nameof(AdminAuditEntryRow.ActorAccountId)]
                    || entry.Property(row => row.ActorAccountId).CurrentValue is not null)
                {
                    throw new AdminAuditAppendOnlyException(
                        "The admin audit log is append-only: a recorded action cannot be changed"
                        + $" (tried to change {string.Join(", ", changed)}).");
                }
            }
        }
    }
}

/// <summary>An attempt to change or delete a recorded action (RP.3.1). Always a defect in the calling code.</summary>
public sealed class AdminAuditAppendOnlyException(string message) : InvalidOperationException(message);
