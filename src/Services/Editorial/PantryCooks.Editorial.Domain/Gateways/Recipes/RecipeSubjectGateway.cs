using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Editorial.Domain.Gateways.Recipes;

/// <summary>Which recipe a slug names, as far as the test kitchen's desk is concerned (ED-01, RP.4.2).</summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Title">Its title, as its author wrote it.</param>
/// <param name="Slug">The slug it is read at now, which a retired slug may have redirected to.</param>
/// <param name="Source">Its source. Only an editorial recipe is ever tested.</param>
/// <param name="Status">Where it is: a draft, published, hidden, retired.</param>
/// <param name="TestedAt">
/// When the recipe already carries the mark, as Recipes holds it, or null — which is not the same as a verdict of
/// this desk's: a mark RP.1.7's interim route left, or the development seeder's, has no verdict behind it.
/// </param>
internal sealed record RecipeSubject(
    Guid RecipeId, string Title, string Slug, string Source, string Status, DateTimeOffset? TestedAt);

/// <summary>
/// Recipes, as Editorial reads it: which recipe a slug names, asked once when a member of the desk looks one up or
/// records a verdict about it (ED-01, RP.4.2). Another PantryCooks service is an external system, so this is a
/// Gateway and nothing else in Editorial calls Recipes (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
/// <remarks>
/// <b>One hop, and the only one.</b> <c>.claude/rules/services.md</c> allows a request one synchronous call to
/// another service, for a read it cannot wait on; this is Editorial's. It is never made on a list — the desk's own
/// page is answered from Editorial's rows alone — and never to decide anything Recipes decides for itself.
/// </remarks>
internal interface IRecipeSubjectGateway
{
    /// <summary>
    /// The recipe that id names, or null when Recipes answers for none: an unknown recipe and an account's own
    /// private copy alike, which is one answer on purpose (PC-136).
    /// </summary>
    /// <exception cref="HttpRequestException">Recipes could not be reached, or refused.</exception>
    Task<RecipeSubject?> FindAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The same, by the slug on the recipe's page — current or retired, so a redirect still finds it.</summary>
    /// <exception cref="HttpRequestException">Recipes could not be reached, or refused.</exception>
    Task<RecipeSubject?> FindBySlugAsync(string slug, CancellationToken cancellationToken);
}

/// <summary>
/// Over Recipes' typed internal client, which carries the service token, the service discovery and the ceiling on
/// the whole call (<c>AddInternalServiceClient</c>). Recipes' types stop here.
/// </summary>
internal sealed class RecipeSubjectGateway(RecipesInternalClient recipes) : IRecipeSubjectGateway
{
    public async Task<RecipeSubject?> FindAsync(Guid recipeId, CancellationToken cancellationToken) =>
        Map(await recipes.GetTestSubjectAsync(recipeId, cancellationToken).ConfigureAwait(false));

    public async Task<RecipeSubject?> FindBySlugAsync(string slug, CancellationToken cancellationToken) =>
        Map(await recipes.GetTestSubjectBySlugAsync(slug, cancellationToken).ConfigureAwait(false));

    private static RecipeSubject? Map(RecipeTestSubjectV1? subject) =>
        subject is null
            ? null
            : new RecipeSubject(
                subject.RecipeId, subject.Title, subject.Slug, subject.Source, subject.Status, subject.TestedAt);
}
