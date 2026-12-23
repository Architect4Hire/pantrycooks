using System.Net.Http.Json;
using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Catalog.Contracts;

/// <summary>
/// The eight kinds of term a recipe is described by (RC-06): published vocabulary, because a term's facet travels in
/// <see cref="TaxonomyTermChangedV1"/> and is what a consumer files it under (RP.1.6).
/// </summary>
/// <remarks>
/// The list is closed. A facet Catalog adds later is new vocabulary every consumer has to be taught, and a consumer
/// that has not been keeps the term and offers it nowhere (<c>.claude/rules/messaging.md</c>, "Versioning").
/// </remarks>
public static class TaxonomyFacets
{
    public const string Cuisine = "cuisine";

    public const string Course = "course";

    public const string MealType = "meal-type";

    public const string Occasion = "occasion";

    public const string Season = "season";

    /// <summary>
    /// What a recipe is mostly made of — chicken, beans, pasta — as a label to browse by. Not a canonical ingredient:
    /// nothing about allergens or a pantry is ever decided from it.
    /// </summary>
    public const string MainIngredient = "main-ingredient";

    public const string Technique = "technique";

    public const string Equipment = "equipment";

    /// <summary>Every facet, in the order a recipe page lists them.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Cuisine, Course, MealType, Occasion, Season, MainIngredient, Technique, Equipment];
}

/// <summary>Where a term is in its life (RP.1.6, and RP.4.5's editors move it between them).</summary>
public static class TaxonomyTermStates
{
    /// <summary>Offered: a recipe may be given it.</summary>
    public const string Active = "active";

    /// <summary>
    /// No longer offered. A recipe that has it keeps it, and a public page no longer shows it. A term in use is
    /// retired, never deleted (AD-04), and a retired term can be reinstated.
    /// </summary>
    public const string Retired = "retired";

    /// <summary>
    /// The same term as another, which now answers for it (AD-04, RP.4.5). Its recipes are the survivor's: a
    /// consumer rewrites its own references to <c>MergedIntoId</c> from the event that says so, and Search answers
    /// the merged term's hub address with a redirect to the survivor's. Final: there is no unmerge, because the
    /// references it rewrote cannot be told from the survivor's own.
    /// </summary>
    public const string Merged = "merged";

    /// <summary>Every state, in the order an editor's filter offers them.</summary>
    public static IReadOnlyList<string> All { get; } = [Active, Retired, Merged];

    /// <summary>Whether <paramref name="state"/> is one of the three.</summary>
    public static bool IsKnown(string? state) => state is not null && All.Contains(state, StringComparer.Ordinal);
}

/// <summary>The locale every term has words in: Catalog refuses a term without them (NF-12).</summary>
public static class TaxonomyLocales
{
    public const string Default = "en-US";
}

/// <summary>
/// A term's words in one locale: the name every page shows it by, and — where an editor has written it — the landing
/// copy of the page that browses it (AD-04, RP.4.5).
/// </summary>
/// <remarks>
/// The copy is the term's, not a hub's: Catalog knows nothing of hubs, and which facets have a page that draws it is
/// Search's closed list (<c>HubKinds</c>). A term in a facet nothing browses may carry copy, and nothing shows it
/// until something does.
/// </remarks>
/// <param name="Locale">A BCP 47 tag the catalogue serves: <c>en-US</c>.</param>
/// <param name="Name">The words a page shows: "Middle Eastern".</param>
/// <param name="Lede">
/// One sentence under the title of the page that browses this term, and that page's description. Null where nobody
/// has written one, which a consumer reads as "write your own words for it" and never as an empty sentence.
/// </param>
/// <param name="Paragraphs">
/// That page's landing copy in prose, a paragraph to an entry. Null where nobody has written any; never a list of
/// what the page lists. A consumer that has no page for this term ignores both.
/// </param>
public sealed record TaxonomyTermNameV1(
    string Locale, string Name, string? Lede = null, IReadOnlyList<string>? Paragraphs = null);

/// <summary>
/// A taxonomy term was created, or changed (RP.1.6): the whole term as it now stands, so a consumer's projection is
/// written from this message alone. Published in the same transaction as the change, from Catalog's outbox.
/// </summary>
/// <remarks>
/// <para>
/// A term is platform reference data: nothing here is anyone's, and there is no account or household in the
/// envelope.
/// </para>
/// <para>
/// <paramref name="Version"/> rises by one with every change to the term, so a consumer applies the message only
/// when it is newer than what it holds (<c>ProjectionGuard</c>), whatever order deliveries arrive in — and a backfill
/// read from <see cref="CatalogInternalRoutes.TaxonomyTerms"/> and a delivery of this event are applied by the one
/// rule, since both carry the version.
/// </para>
/// </remarks>
/// <param name="TermId">The term: what a recipe stores, and what never changes.</param>
/// <param name="Facet">One of <see cref="TaxonomyFacets"/>.</param>
/// <param name="Key">
/// Its key within its facet — <c>italian</c> — chosen once and never changed: what an editor names it by and what a
/// hub's URL is built from.
/// </param>
/// <param name="State">One of <see cref="TaxonomyTermStates"/>; a state a consumer does not know is not offered.</param>
/// <param name="Version">The term's version, rising by one with each change.</param>
/// <param name="Names">Its words in every locale it has them, <see cref="TaxonomyLocales.Default"/> among them.</param>
/// <param name="MergedIntoId">
/// The term this one was merged into and that now answers for it (AD-04, RP.4.5), null unless
/// <paramref name="State"/> is <see cref="TaxonomyTermStates.Merged"/> — and null from a producer that predates this
/// field, which a consumer reads as "not merged". A consumer rewrites its own references from this term to that one
/// and keeps the pointer, so a reference written later by a message in flight is still read as the survivor's.
/// </param>
[IntegrationEvent("Catalog.TaxonomyTermChanged", 1)]
public sealed record TaxonomyTermChangedV1(
    Guid TermId,
    string Facet,
    string Key,
    string State,
    int Version,
    IReadOnlyList<TaxonomyTermNameV1> Names,
    Guid? MergedIntoId = null) : IIntegrationEvent;

/// <summary>One term as the internal read answers it: the same facts <see cref="TaxonomyTermChangedV1"/> carries.</summary>
/// <param name="TermId">The term.</param>
/// <param name="Facet">One of <see cref="TaxonomyFacets"/>.</param>
/// <param name="Key">Its key within its facet.</param>
/// <param name="State">One of <see cref="TaxonomyTermStates"/>.</param>
/// <param name="Version">Its version, as the event would carry it.</param>
/// <param name="Names">Its words in every locale it has them.</param>
/// <param name="MergedIntoId">The term that answers for it, null unless its state is merged (RP.4.5).</param>
public sealed record TaxonomyTermV1(
    Guid TermId,
    string Facet,
    string Key,
    string State,
    int Version,
    IReadOnlyList<TaxonomyTermNameV1> Names,
    Guid? MergedIntoId = null);

/// <summary>Every term Catalog holds, in every state: what a consumer's projection is filled from.</summary>
/// <param name="Terms">Every term, ordered by facet and key.</param>
public sealed record TaxonomyTermsV1(IReadOnlyList<TaxonomyTermV1> Terms);

/// <summary>Catalog's <c>/internal/v1/</c> routes: service tokens only, never routed from a browser.</summary>
public static class CatalogInternalRoutes
{
    /// <summary>
    /// Every taxonomy term, for a consumer filling its projection when it starts (RP.1.6, PC-60's backfill): one
    /// synchronous read, made by a service for itself and never inside a user's request.
    /// </summary>
    public const string TaxonomyTerms = "internal/v1/catalog/taxonomy-terms";

    /// <summary>
    /// Every canonical ingredient in every state, a page of <see cref="MaxIngredientsPage"/> at a time in key order
    /// (RP.1.8, PC-141): what a consumer of <see cref="IngredientChangedV1"/> fills its projection from when it
    /// starts. <c>?after={key}</c> asks for the page after that key.
    /// </summary>
    public const string Ingredients = "internal/v1/catalog/ingredients";

    /// <summary>How many ingredients one page of <see cref="Ingredients"/> holds.</summary>
    public const int MaxIngredientsPage = 500;
}

/// <summary>
/// The typed client for Catalog's internal API. Registered by the caller's Api with
/// <c>AddInternalServiceClient&lt;CatalogInternalClient&gt;</c> — service discovery, a service token for Catalog's
/// audience, and a ceiling on the whole call — and used only from a Gateway class
/// (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
public sealed class CatalogInternalClient(HttpClient http)
{
    /// <summary>The Aspire resource the client is pointed at.</summary>
    public const string Resource = CatalogService.Name + "-api";

    /// <summary>Every taxonomy term Catalog holds.</summary>
    /// <exception cref="HttpRequestException">Catalog answered with anything but success.</exception>
    public async Task<TaxonomyTermsV1> GetTaxonomyTermsAsync(CancellationToken cancellationToken)
    {
        var terms = await http
            .GetFromJsonAsync<TaxonomyTermsV1>(CatalogInternalRoutes.TaxonomyTerms, cancellationToken)
            .ConfigureAwait(false);

        return terms ?? throw new HttpRequestException("Catalog answered the taxonomy read with no body.");
    }

    /// <summary>One page of every ingredient Catalog holds, after <paramref name="afterKey"/> in key order.</summary>
    /// <exception cref="HttpRequestException">Catalog answered with anything but success.</exception>
    public async Task<IngredientsPageV1> GetIngredientsAsync(string? afterKey, CancellationToken cancellationToken)
    {
        var route = afterKey is null
            ? CatalogInternalRoutes.Ingredients
            : $"{CatalogInternalRoutes.Ingredients}?after={Uri.EscapeDataString(afterKey)}";

        var page = await http.GetFromJsonAsync<IngredientsPageV1>(route, cancellationToken).ConfigureAwait(false);

        return page ?? throw new HttpRequestException("Catalog answered the ingredient read with no body.");
    }
}
