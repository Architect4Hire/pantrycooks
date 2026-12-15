using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// Recipes' internal read of a member's own draft, as a test drives it (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// A fake rather than a stub, because what the three capabilities do with each answer is the thing worth testing: a
/// draft that is gone, a Recipes that is down, an answer about a different recipe and an answer about somebody else's
/// recipe each take their own path, and the last two are the guards that stand in for the envelope's cross-owner
/// check when retrieval is by id.
/// </remarks>
public sealed class FakeRecipeDrafts : IRecipeDraftGateway
{
    private readonly Dictionary<(Guid RecipeId, Guid AccountId), RecipeAssistDraftV1> drafts = [];

    /// <summary>Every (recipe, account) pair it was asked about, in order.</summary>
    public List<(Guid RecipeId, Guid AccountId)> Asked { get; } = [];

    /// <summary>What it throws instead of answering, or null.</summary>
    public Exception? Throws { get; set; }

    /// <summary>What it answers whatever it is asked, or null to answer from <see cref="Holds"/>.</summary>
    public RecipeAssistDraftV1? AnswersInstead { get; set; }

    /// <summary>Puts one draft there, as Recipes answers it.</summary>
    public RecipeAssistDraftV1 Holds(
        Guid recipeId,
        Guid accountId,
        string title = "Weeknight rigatoni",
        string? summary = null,
        int? servings = 4,
        IReadOnlyList<RecipeAssistLineV1>? lines = null,
        IReadOnlyList<RecipeAssistStepV1>? steps = null,
        IReadOnlyList<RecipeAssistTermV1>? offered = null,
        IReadOnlyList<RecipeAssistTermV1>? held = null)
    {
        var draft = new RecipeAssistDraftV1(
            recipeId,
            accountId,
            "draft",
            Version: 3,
            title,
            summary,
            servings,
            lines ?? [Line("1 lb rigatoni")],
            steps ?? [new RecipeAssistStepV1(1, "Boil the pasta.")],
            offered ?? [new RecipeAssistTermV1("cuisine", "italian"), new RecipeAssistTermV1("course", "main-dish")],
            held ?? []);

        drafts[(recipeId, accountId)] = draft;
        return draft;
    }

    /// <summary>One line the parser was unsure of, with the candidates Recipes' own matcher found.</summary>
    public static RecipeAssistLineV1 Line(
        string text, params (Guid Id, string Key, string Name)[] candidates) =>
        new(
            Guid.CreateVersion7(),
            text,
            candidates.Length > 0 ? "needs-review" : "parsed",
            candidates.Length > 0 ? ["no-ingredient"] : [],
            [.. candidates.Select(candidate => new RecipeAssistCandidateV1(candidate.Id, candidate.Key, candidate.Name))]);

    public Task<RecipeAssistDraftV1?> FindDraftAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken)
    {
        Asked.Add((recipeId, accountId));

        if (Throws is { } exception)
        {
            throw exception;
        }

        return Task.FromResult(
            AnswersInstead ?? (drafts.TryGetValue((recipeId, accountId), out var draft) ? draft : null));
    }
}
