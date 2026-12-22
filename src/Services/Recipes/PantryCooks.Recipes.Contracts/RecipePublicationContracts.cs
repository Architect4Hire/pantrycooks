using System.Net.Http.Json;
using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Recipes.Contracts;

/// <summary>
/// What a published recipe now shows the public, every time that changes (RP.1.13, PC-178): written to Recipes' outbox
/// in the same transaction as the change — a publication, an editor's save of a published recipe, the test kitchen's
/// mark, a line's confirmed or re-swept parse, a picture taken off with its account — so a consumer's copy is written
/// from this message alone. Search's index is the first consumer; Household's pantry match (RP.6.x) and Community
/// follow.
/// </summary>
/// <remarks>
/// <para>
/// Published content only. A draft, and an imported or AI-adapted recipe, is never the subject of this event, whatever
/// its state (RC-10, PC-136): the consumer may index everything it is sent.
/// </para>
/// <para>
/// There are no versions of a recipe yet (RC-11 is RP.10.13's; PC-108), so "version" is the recipe as it stands.
/// <paramref name="Revision"/> rises with every message about the recipe, so a consumer applies one only when it is
/// newer than what it holds, in whatever order deliveries arrive; the internal read
/// (<see cref="RecipesInternalRoutes.PublishedRecipes"/>) carries the same revision and is applied by the same rule.
/// </para>
/// <para>
/// Facts, not the aggregate: the author's own text of each ingredient line with the canonical ingredient its trusted
/// parse names, the taxonomy term ids (names and states are Catalog's, which a consumer projects itself), and what a
/// card draws.
/// </para>
/// <para>
/// <b>The author is an opaque account id, for a consumer that answers for that account's own content</b>
/// (<see cref="AuthorAccountId"/>, RP.3.9): Community keeps it on its copy of the publications so a cook's public
/// profile can list the recipes they wrote. It is not a byline — Recipes sends no name, and the name on a page is
/// Community's profile or, for an editorial recipe, RP.4.3's byline. A consumer that has no use for it holds
/// nothing: Search does not index it and is still not a participant in an account's deletion (PC-181), and a
/// consumer that does store it joins that workflow in the change that starts to
/// (<c>.claude/rules/tenancy.md</c>).
/// </para>
/// <para>
/// The diet tags and allergen flags are the ones in effect on this read (RP.1.16, PC-196), computed by RP.1.9's rules
/// from the same record the public page is drawn from, so the event can never say more than the page does. They are a
/// recipe's, not a person's: what a food is made from and which diets it suits is platform reference data, which is
/// why the event guard allows these two fields by a reviewed exception, as Catalog's own answers are allowed (PC-155).
/// </para>
/// </remarks>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Revision">This message's place in the recipe's sequence; higher is newer.</param>
/// <param name="Slug">The slug it is read by now.</param>
/// <param name="Title">The author's title.</param>
/// <param name="Summary">The sentence or two under it, or null.</param>
/// <param name="Source">One of Recipes' public sources: <c>editorial</c>, <c>community</c>, <c>pantrypress</c>, <c>creatorpantry</c>.</param>
/// <param name="IngredientLines">Every ingredient line in the author's order, across its groups.</param>
/// <param name="TaxonomyTermIds">Catalog's ids of every term the recipe is described by, retired ones included.</param>
/// <param name="TotalMinutes">Total time, the sum of the parts entered, or null when none was (PC-122).</param>
/// <param name="Difficulty"><c>easy</c>, <c>medium</c>, <c>hard</c>, or null.</param>
/// <param name="Tested">Whether the test kitchen has marked it tested.</param>
/// <param name="DietTags">
/// Every diet tag in effect, in RP.1.9's order, or null from a producer that predates them — which a consumer reads
/// as nothing known, never as suitable (RP.1.16, PC-196).
/// </param>
/// <param name="AllergenTags">Every allergen flag in effect, in the catalogue's order, or null likewise.</param>
/// <param name="HeroPicture">The picture at the top of its page, or null.</param>
/// <param name="PublishedAt">When it first became public.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="AuthorAccountId">
/// The account that wrote it, null once that account has been deleted (<c>AccountErasure.Anonymize</c>, PC-137), and
/// null from a producer that predates this field — which a consumer reads as "nobody is named", never as its own
/// absence of a record (RP.3.9).
/// </param>
[IntegrationEvent("Recipes.RecipeVersionPublished", 1)]
public sealed record RecipeVersionPublishedV1(
    Guid RecipeId,
    long Revision,
    string Slug,
    string Title,
    string? Summary,
    string Source,
    IReadOnlyList<PublishedIngredientLineV1> IngredientLines,
    IReadOnlyList<Guid> TaxonomyTermIds,
    int? TotalMinutes,
    string? Difficulty,
    bool Tested,
    PublishedPictureV1? HeroPicture,
    DateTimeOffset PublishedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PublishedRecipeTagV1>? DietTags = null,
    IReadOnlyList<PublishedRecipeTagV1>? AllergenTags = null,
    Guid? AuthorAccountId = null) : IIntegrationEvent;

/// <summary>
/// One diet tag or allergen flag of a published recipe, in the state in effect — computed from its ingredients, or a
/// moderator's override (RP.1.9, RC-07). A label worked out from what the recipe is made of: never a health claim,
/// never a guarantee, and a state that is not confirmed is never "free of" or "suitable".
/// </summary>
/// <param name="Key">The tag: an allergen's key (<c>milk</c>) or a diet's (<c>vegan</c>).</param>
/// <param name="State">
/// An allergen: <c>contains</c>, <c>does-not-contain</c> or <c>not-confirmed</c>. A diet: <c>suitable</c>,
/// <c>not-suitable</c> or <c>not-confirmed</c>. A key or a state a consumer has not been taught means nothing known.
/// </param>
public sealed record PublishedRecipeTagV1(string Key, string State);

/// <summary>One ingredient line of a published recipe.</summary>
/// <param name="Text">The line as its author wrote it: "2 courgettes, sliced".</param>
/// <param name="IngredientId">
/// Catalog's ingredient the line's parse names, when that parse is one used without a person (<c>parsed</c> or
/// <c>confirmed</c>, PC-145); null otherwise. Never a guess.
/// </param>
public sealed record PublishedIngredientLineV1(string Text, Guid? IngredientId);

/// <summary>A published picture: what a card needs to draw it, and nothing about who took it.</summary>
/// <param name="AssetId">Media's asset id.</param>
/// <param name="Width">The intrinsic width.</param>
/// <param name="Height">The intrinsic height.</param>
/// <param name="AltText">What is visible in it, in the uploader's words, or null.</param>
/// <param name="Renditions">Every rendition Media made; its URL is <c>MediaRoutes.RenditionUrl(id)</c>.</param>
public sealed record PublishedPictureV1(
    Guid AssetId, int Width, int Height, string? AltText, IReadOnlyList<PublishedRenditionV1> Renditions);

/// <summary>One rendition of a published picture.</summary>
public sealed record PublishedRenditionV1(Guid Id, string Format, string MediaType, int Width, int Height);

/// <summary>One page of every published recipe, each as <see cref="RecipeVersionPublishedV1"/> would carry it.</summary>
/// <param name="Recipes">The recipes on this page, in id order.</param>
/// <param name="NextAfter">The id to ask after for the next page, or null on the last.</param>
public sealed record PublishedRecipesPageV1(IReadOnlyList<RecipeVersionPublishedV1> Recipes, Guid? NextAfter);

/// <summary>Recipes' internal routes (<c>/internal/v1/...</c>): service tokens only, never routed from a browser.</summary>
public static class RecipesInternalRoutes
{
    /// <summary>
    /// Every published recipe, a page of <see cref="MaxPublishedPage"/> at a time in id order (RP.1.13, PC-179): what a
    /// consumer of <see cref="RecipeVersionPublishedV1"/> fills an empty copy from. <c>?after={id}</c> asks for the page
    /// after that recipe. One synchronous read, made by a service for itself and never inside a user's request.
    /// </summary>
    public const string PublishedRecipes = "internal/v1/recipes/published";

    /// <summary>How many recipes one page of <see cref="PublishedRecipes"/> holds.</summary>
    public const int MaxPublishedPage = 100;

    /// <summary>
    /// One member's own draft, as the AI service reads it before proposing tags, line readings or a nutrition
    /// estimate (AI-04, RP.3.6). <c>?account=</c> names the account the work is being done for, and the recipe is
    /// resolved inside it: a recipe that account did not write answers exactly as one that does not exist.
    /// </summary>
    /// <remarks>
    /// One synchronous read, made by a worker rather than inside anybody's request, and the only hop that run makes.
    /// It answers for a draft and for nothing else: a recipe with the moderators, a published one and a private copy
    /// are all 404 here, because the help is help with writing and there is nothing to write once a recipe has gone.
    /// </remarks>
    public const string AssistDraft = "internal/v1/recipes/assist";

    /// <summary>That route for one recipe, read for one account.</summary>
    public static string AssistDraftFor(Guid recipeId, Guid accountId) =>
        $"{AssistDraft}/{recipeId:D}?account={accountId:D}";

    /// <summary>
    /// Which recipe a slug names, as the test kitchen's desk reads it before recording a verdict about it (ED-01,
    /// RP.4.2). One synchronous read, made when a member of the desk asks and never on a list.
    /// </summary>
    /// <remarks>
    /// It answers for a recipe in any state, because the kitchen cooks a recipe before it is published as well as
    /// after, and for a <b>public source only</b>: an account's own imported or AI-adapted copy is 404 here, exactly
    /// as it is to an editor (PC-136), and a slug nobody has looks the same, so no caller can tell an inaccessible
    /// recipe from a missing one.
    /// </remarks>
    public const string TestSubject = "internal/v1/recipes/test-kitchen";

    /// <summary>That route for one recipe, by the id a verdict is kept under.</summary>
    public static string TestSubjectFor(Guid recipeId) => $"{TestSubject}/{recipeId:D}";

    /// <summary>
    /// That route for one slug, current or retired — how a member of the desk finds a recipe, by the address on its
    /// page.
    /// </summary>
    public static string TestSubjectForSlug(string slug) => $"{TestSubject}/slugs/{Uri.EscapeDataString(slug)}";
}

/// <summary>
/// Which recipe a slug names, for the service recording the test kitchen's verdict about it (ED-01, RP.4.2).
/// </summary>
/// <remarks>
/// Facts a desk needs to name the recipe on screen and to refuse a verdict about one the kitchen does not test. It
/// is not a copy of the recipe: nothing here is stored as an answer to a later question, and the recipe's own page
/// reads its title from Recipes, which owns it.
/// </remarks>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Title">Its title, as its author wrote it.</param>
/// <param name="Slug">The slug it is read at now, which may not be the one that was asked for.</param>
/// <param name="Source">
/// One of Recipes' public sources: <c>editorial</c>, <c>community</c>, <c>pantrypress</c>, <c>creatorpantry</c>.
/// Only an editorial recipe is ever tested (ED-01), and a source never changes.
/// </param>
/// <param name="Status">Where it is: <c>draft</c>, <c>submitted</c>, <c>in-review</c>, <c>published</c>, <c>hidden</c>, <c>retired</c>.</param>
/// <param name="TestedAt">
/// When the recipe carries the test kitchen's mark, as Recipes holds it, or null. It is here so a desk can see a mark
/// it has no verdict of its own behind — one RP.1.7's interim route left, or the development seeder's — rather than
/// showing a recipe as untested that every reader sees a badge on.
/// </param>
public sealed record RecipeTestSubjectV1(
    Guid RecipeId, string Title, string Slug, string Source, string Status, DateTimeOffset? TestedAt = null);

/// <summary>
/// The typed client for Recipes' internal API. Registered by the caller's Api with
/// <c>AddInternalServiceClient&lt;RecipesInternalClient&gt;</c> and used only from a Gateway class
/// (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
public sealed class RecipesInternalClient(HttpClient http)
{
    /// <summary>The Aspire resource the client is pointed at.</summary>
    public const string Resource = RecipesService.Name + "-api";

    /// <summary>One page of every published recipe, after <paramref name="after"/> in id order.</summary>
    /// <exception cref="HttpRequestException">Recipes answered with anything but success.</exception>
    public async Task<PublishedRecipesPageV1> GetPublishedRecipesAsync(Guid? after, CancellationToken cancellationToken)
    {
        var route = after is { } id
            ? $"{RecipesInternalRoutes.PublishedRecipes}?after={id:D}"
            : RecipesInternalRoutes.PublishedRecipes;

        var page = await http.GetFromJsonAsync<PublishedRecipesPageV1>(route, cancellationToken).ConfigureAwait(false);

        return page ?? throw new HttpRequestException("Recipes answered the published-recipe read with no body.");
    }

    /// <summary>
    /// One member's own draft, or null when Recipes holds no draft with that id for that account — which a recipe
    /// since sent, published or deleted all look like, and none of which is worth retrying.
    /// </summary>
    /// <exception cref="HttpRequestException">Recipes could not be reached, or refused.</exception>
    public async Task<RecipeAssistDraftV1?> GetAssistDraftAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(http);

        using var answer = await http
            .GetAsync(
                new Uri(RecipesInternalRoutes.AssistDraftFor(recipeId, accountId), UriKind.Relative),
                cancellationToken)
            .ConfigureAwait(false);

        if (answer.StatusCode is System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        answer.EnsureSuccessStatusCode();

        return await answer.Content
            .ReadFromJsonAsync<RecipeAssistDraftV1>(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Which recipe <paramref name="recipeId"/> names, or null when Recipes holds none it will answer for — an
    /// unknown recipe and an account's own private copy alike (ED-01, RP.4.2).
    /// </summary>
    /// <exception cref="HttpRequestException">Recipes could not be reached, or refused.</exception>
    public Task<RecipeTestSubjectV1?> GetTestSubjectAsync(Guid recipeId, CancellationToken cancellationToken) =>
        TestSubjectAsync(RecipesInternalRoutes.TestSubjectFor(recipeId), cancellationToken);

    /// <summary>The same, by the slug on the recipe's page, current or retired.</summary>
    /// <exception cref="HttpRequestException">Recipes could not be reached, or refused.</exception>
    public Task<RecipeTestSubjectV1?> GetTestSubjectBySlugAsync(string slug, CancellationToken cancellationToken) =>
        TestSubjectAsync(RecipesInternalRoutes.TestSubjectForSlug(slug), cancellationToken);

    /// <summary>
    /// A published recipe's lines at the serving count and in the system a cook's page showed (SL-01, RP.5.2), or null
    /// when there is no published recipe with that id — a draft, a hidden one and an account's own private copy look the
    /// same.
    /// </summary>
    /// <exception cref="HttpRequestException">Recipes could not be reached, or refused the serving count or the system.</exception>
    public async Task<RecipeShoppingV1?> GetShoppingAsync(
        Guid recipeId, int? servings, string? units, CancellationToken cancellationToken)
    {
        using var answer = await http
            .GetAsync(new Uri(RecipeShoppingRoutes.For(recipeId, servings, units), UriKind.Relative), cancellationToken)
            .ConfigureAwait(false);

        if (answer.StatusCode is System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        answer.EnsureSuccessStatusCode();

        return await answer.Content.ReadFromJsonAsync<RecipeShoppingV1>(cancellationToken).ConfigureAwait(false);
    }

    private async Task<RecipeTestSubjectV1?> TestSubjectAsync(string route, CancellationToken cancellationToken)
    {
        using var answer = await http
            .GetAsync(new Uri(route, UriKind.Relative), cancellationToken)
            .ConfigureAwait(false);

        if (answer.StatusCode is System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        answer.EnsureSuccessStatusCode();

        return await answer.Content
            .ReadFromJsonAsync<RecipeTestSubjectV1>(cancellationToken)
            .ConfigureAwait(false);
    }
}
