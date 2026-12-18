using PantryCooks.Editorial.Domain.Gateways.Recipes;

namespace PantryCooks.Editorial.Tests.Support;

/// <summary>
/// Recipes, as the test kitchen's desk sees it (ED-01, RP.4.2): a stand-in for the one synchronous hop, so a test can
/// say what the recipe library answers — a recipe, nothing, or a service that is down.
/// </summary>
/// <remarks>
/// The real gateway is over Recipes' typed internal client, which the Api registers with its service token and
/// discovery. What this stands in for is the answer, not the transport.
/// </remarks>
internal sealed class TestRecipes : IRecipeSubjectGateway
{
    private readonly Dictionary<Guid, RecipeSubject> byId = [];
    private readonly Dictionary<string, Guid> bySlug = new(StringComparer.Ordinal);

    /// <summary>What the next call throws, where a test is about Recipes being unreachable.</summary>
    public Exception? Fails { get; set; }

    /// <summary>How many times the desk has asked.</summary>
    public int Asked { get; private set; }

    /// <summary>
    /// Puts a recipe in the library. Its slug answers too, and so does every slug it has left behind, as Recipes'
    /// own read answers a retired slug (PC-98).
    /// </summary>
    public RecipeSubject Holding(
        string slug,
        string title = "Roast chicken with lemon",
        string source = "editorial",
        string status = "published",
        Guid? recipeId = null,
        DateTimeOffset? testedAt = null,
        params string[] retiredSlugs)
    {
        var subject = new RecipeSubject(recipeId ?? Guid.CreateVersion7(), title, slug, source, status, testedAt);

        byId[subject.RecipeId] = subject;
        bySlug[slug] = subject.RecipeId;

        foreach (var retired in retiredSlugs)
        {
            bySlug[retired] = subject.RecipeId;
        }

        return subject;
    }

    /// <summary>Takes a recipe out of the library, so the desk reads nothing for it.</summary>
    public void Forget(Guid recipeId)
    {
        byId.Remove(recipeId);
        foreach (var slug in bySlug.Where(pair => pair.Value == recipeId).Select(pair => pair.Key).ToList())
        {
            bySlug.Remove(slug);
        }
    }

    public Task<RecipeSubject?> FindAsync(Guid recipeId, CancellationToken cancellationToken) =>
        Answer(byId.TryGetValue(recipeId, out var subject) ? subject : null);

    public Task<RecipeSubject?> FindBySlugAsync(string slug, CancellationToken cancellationToken) =>
        Answer(bySlug.TryGetValue(slug, out var id) && byId.TryGetValue(id, out var subject) ? subject : null);

    private Task<RecipeSubject?> Answer(RecipeSubject? subject)
    {
        Asked++;

        return Fails is { } failure ? Task.FromException<RecipeSubject?>(failure) : Task.FromResult(subject);
    }
}
