using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>What a write to the test kitchen's verdict did.</summary>
internal enum RecipeTestWriteOutcome
{
    /// <summary>It was written, and the event is in the outbox with it.</summary>
    Written,

    /// <summary>The kitchen has recorded nothing about that recipe.</summary>
    NotFound,

    /// <summary>The verdict changed under the caller. Nothing was written.</summary>
    Stale,
}

/// <summary>A write, and the verdict as it stands afterwards.</summary>
internal sealed record RecipeTestWrite(RecipeTestWriteOutcome Outcome, RecipeTest? Test)
{
    public static RecipeTestWrite Refused(RecipeTestWriteOutcome outcome) => new(outcome, null);
}

/// <summary>
/// The test kitchen's complete persistence operations (ED-01, RP.4.2). Three things commit together on every write:
/// the verdict, its row in the append-only admin audit log, and <c>Editorial.RecipeTested.v1</c> in the outbox.
/// </summary>
/// <remarks>
/// The event is Editorial's only way of telling Recipes anything, so it goes in the same transaction as the verdict
/// and nowhere else: a verdict recorded without its event would be a badge the desk believes is up and the recipe
/// page has never heard of (<c>.claude/rules/messaging.md</c>, "Publishing").
/// </remarks>
internal interface IRecipeTestDataLayer
{
    /// <summary>One recipe's verdict, as a read.</summary>
    Task<RecipeTest?> ReadAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>One page of the desk's verdicts, newest change first, and whether there is another.</summary>
    Task<(IReadOnlyList<RecipeTest> Tests, bool More)> PageAsync(
        string? state, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Records the kitchen's verdict about a recipe — the first one, or a re-reading of one withdrawn, or new
    /// notes on one standing — from the version the caller read, with its audit row and its event.
    /// </summary>
    Task<RecipeTestWrite> RecordAsync(
        Guid recipeId, int version, string recipeTitle, string recipeSlug, string? notes, Guid testerAccountId,
        AdminAuditEntryDraft audit, CancellationToken cancellationToken);

    /// <summary>
    /// Withdraws the verdict: the row stays, its date and its notes go, and the event tells Recipes to take the mark
    /// off.
    /// </summary>
    Task<RecipeTestWrite> WithdrawAsync(
        Guid recipeId, int version, Guid testerAccountId, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);
}

internal sealed class RecipeTestDataLayer(
    EditorialDbContext context,
    IRecipeTestRepository tests,
    IAdminAuditLog audit,
    IOutbox outbox,
    IClock clock) : EditorialWrites(context, audit), IRecipeTestDataLayer
{
    public Task<RecipeTest?> ReadAsync(Guid recipeId, CancellationToken cancellationToken) =>
        tests.ReadAsync(recipeId, cancellationToken);

    public async Task<(IReadOnlyList<RecipeTest> Tests, bool More)> PageAsync(
        string? state, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var page = await tests.PageAsync(state, after, take + 1, cancellationToken).ConfigureAwait(false);
        return ([.. page.Take(take)], page.Count > take);
    }

    public async Task<RecipeTestWrite> RecordAsync(
        Guid recipeId, int version, string recipeTitle, string recipeSlug, string? notes, Guid testerAccountId,
        AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        var write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.NotFound);

        await InTransactionAsync(async ct =>
        {
            Audit.Record(recorded);

            var inserted = false;
            var test = await tests.FindAsync(recipeId, ct).ConfigureAwait(false);

            if (test is null)
            {
                // The kitchen has never said anything about this recipe. Version 0 is what a caller reads for one of
                // those, and anything else means they are acting on a verdict that has since been withdrawn and
                // deleted — which cannot happen, a withdrawal keeping its row, so it is a wrong version like any
                // other.
                if (version != 0)
                {
                    write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.Stale);
                    return false;
                }

                var created = clock.UtcNow;
                test = new RecipeTest
                {
                    RecipeId = recipeId,
                    RecipeTitle = recipeTitle,
                    RecipeSlug = recipeSlug,
                    TestedAt = created,
                    Notes = notes,
                    TesterAccountId = testerAccountId,
                    CreatedAt = created,
                    UpdatedAt = created,
                    Version = 1,
                };

                tests.Add(test);
                inserted = true;
            }
            else
            {
                if (test.Version != version)
                {
                    write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.Stale);
                    return false;
                }

                var now = clock.UtcNow;

                // Set once per spell of being tested: new notes on a standing verdict do not move the date the
                // recipe became tested, and a verdict recorded again after a withdrawal starts a new one.
                test.TestedAt ??= now;
                test.Notes = notes;
                test.RecipeTitle = recipeTitle;
                test.RecipeSlug = recipeSlug;
                test.TesterAccountId = testerAccountId;
                test.UpdatedAt = now;
                test.Version++;
            }

            outbox.Enqueue(new RecipeTestedV1(test.RecipeId, test.Version, test.TestedAt, test.Notes));

            try
            {
                await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Two testers acted on one reading. The version's token let exactly one of them write, so the other's
                // audit row and event roll back with its change and they read the verdict again.
                write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.Stale);
                return false;
            }
            catch (DbUpdateException) when (inserted)
            {
                // Two testers recorded a first verdict about one recipe at the same instant and the primary key
                // refused the second — which is what keying the row by the recipe is for. The loser reads it again
                // and finds the verdict that won. Narrowed to the insert: a failure on an update is not a race, and
                // answering "somebody else changed this" to one would send a tester to read a verdict that is
                // exactly as they left it.
                write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.Stale);
                return false;
            }

            write = new RecipeTestWrite(RecipeTestWriteOutcome.Written, test);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }

    public async Task<RecipeTestWrite> WithdrawAsync(
        Guid recipeId, int version, Guid testerAccountId, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        var write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.NotFound);

        await InTransactionAsync(async ct =>
        {
            Audit.Record(recorded);

            var test = await tests.FindAsync(recipeId, ct).ConfigureAwait(false);

            if (test is null)
            {
                write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.NotFound);
                return false;
            }

            if (test.Version != version)
            {
                write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.Stale);
                return false;
            }

            // The row stays and loses the verdict. Deleting it would restart the version, and Recipes orders two
            // verdicts about one recipe by exactly that number.
            test.TestedAt = null;
            test.Notes = null;
            test.TesterAccountId = testerAccountId;
            test.UpdatedAt = clock.UtcNow;
            test.Version++;

            outbox.Enqueue(new RecipeTestedV1(test.RecipeId, test.Version, TestedAt: null, Notes: null));

            try
            {
                await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException)
            {
                write = RecipeTestWrite.Refused(RecipeTestWriteOutcome.Stale);
                return false;
            }

            write = new RecipeTestWrite(RecipeTestWriteOutcome.Written, test);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }
}
