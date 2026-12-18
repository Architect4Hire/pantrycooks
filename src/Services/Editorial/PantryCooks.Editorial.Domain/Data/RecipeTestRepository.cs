using Microsoft.EntityFrameworkCore;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>
/// The test kitchen's EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>, ED-01, RP.4.2).
/// </summary>
internal interface IRecipeTestRepository
{
    /// <summary>One recipe's verdict, tracked, for a write.</summary>
    Task<RecipeTest?> FindAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>One recipe's verdict, untracked, for a read.</summary>
    Task<RecipeTest?> ReadAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the desk's verdicts, newest change first; one more than asked for, so the next cursor is written
    /// only when there really is a next page.
    /// </summary>
    Task<List<RecipeTest>> PageAsync(
        string? state, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Adds a verdict, in the caller's transaction.</summary>
    void Add(RecipeTest test);

    /// <summary>
    /// Clears a deleted account from every verdict it recorded. The verdict stays: what the kitchen found about a
    /// recipe is the recipe's, and whose hand wrote it is the person's (PC-137's rule).
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class RecipeTestRepository(EditorialDbContext context) : IRecipeTestRepository
{
    public Task<RecipeTest?> FindAsync(Guid recipeId, CancellationToken cancellationToken) =>
        context.RecipeTests.SingleOrDefaultAsync(test => test.RecipeId == recipeId, cancellationToken);

    public Task<RecipeTest?> ReadAsync(Guid recipeId, CancellationToken cancellationToken) =>
        context.RecipeTests.AsNoTracking().SingleOrDefaultAsync(test => test.RecipeId == recipeId, cancellationToken);

    public Task<List<RecipeTest>> PageAsync(
        string? state, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var rows = context.RecipeTests.AsNoTracking();

        // The state is the date, so the filter is too: a verdict with no date is one the kitchen has withdrawn.
        rows = state switch
        {
            RecipeTestStates.Tested => rows.Where(test => test.TestedAt != null),
            RecipeTestStates.Withdrawn => rows.Where(test => test.TestedAt == null),
            _ => rows,
        };

        if (after is { } cursor)
        {
            rows = rows.Where(test =>
                test.UpdatedAt < cursor.At
                || (test.UpdatedAt == cursor.At && test.RecipeId.CompareTo(cursor.Id) > 0));
        }

        return rows
            .OrderByDescending(test => test.UpdatedAt)
            .ThenBy(test => test.RecipeId)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public void Add(RecipeTest test) => context.RecipeTests.Add(test);

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.RecipeTests
            .Where(test => test.TesterAccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(test => test.TesterAccountId, (Guid?)null), cancellationToken);
}
