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

    /// <summary>
    /// The facets whose terms each have a public page of their own (BR-02), and so the only ones a term carries
    /// landing copy for (RP.4.5, PC-390). Search builds its hubs from the same three, which its tests hold it to.
    /// </summary>
    public static IReadOnlyList<string> WithHubs { get; } = [Cuisine, MainIngredient, Occasion];
}

/// <summary>Where a term is in its life (RP.1.6), and what its editors move it between (RP.4.5, AD-04).</summary>
public static class TaxonomyTermStates
{
    /// <summary>Offered: a recipe may be given it.</summary>
    public const string Active = "active";

    /// <summary>
    /// No longer offered. A recipe that has it keeps it, and a public page no longer shows it. A term in use is
    /// retired, never deleted (AD-04).
    /// </summary>
    public const string Retired = "retired";

    /// <summary>
    /// A duplicate, for good (RP.4.5, PC-391): it stands for the term it was merged into, which the event names. A
    /// consumer rewrites its references to the survivor, and the old hub's address redirects to the survivor's. Its
    /// key is never used again, so that redirect can never start meaning something else.
    /// </summary>
    public const string Merged = "merged";
}

/// <summary>The locale every term has words in: Catalog refuses a term without them (NF-12).</summary>
public static class TaxonomyLocales
{
    public const string Default = "en-US";
}

/// <summary>A term's name in one locale.</summary>
/// <param name="Locale">A BCP 47 tag the catalogue serves: <c>en-US</c>.</param>
/// <param name="Name">The words a page shows: "Middle Eastern".</param>
public sealed record TaxonomyTermNameV1(string Locale, string Name);

/// <summary>
/// The words of a term's hub in one locale (RP.4.5, PC-390): the sentence under its title and the paragraphs of its
/// "About" section. Plain text, never markup.
/// </summary>
/// <param name="Locale">A BCP 47 tag the catalogue serves: <c>en-US</c>.</param>
/// <param name="Lede">One sentence, which is also the page's description.</param>
/// <param name="Paragraphs">What the hub is, in prose; at least one.</param>
public sealed record TaxonomyTermLandingV1(string Locale, string Lede, IReadOnlyList<string> Paragraphs);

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
/// The term it stands for, when it is <see cref="TaxonomyTermStates.Merged"/>, and null otherwise (RP.4.5). Always a
/// term that is not itself merged: Catalog points every earlier duplicate straight at the survivor, so there is one
/// step and never a chain — though a consumer may hold one for a moment while two events are in flight.
/// </param>
/// <param name="Landing">
/// Its hub's copy in every locale it is written in (RP.4.5). Null or empty for a term with none: no hub, or a hub
/// nobody has written for.
/// </param>
[IntegrationEvent("Catalog.TaxonomyTermChanged", 1)]
public sealed record TaxonomyTermChangedV1(
    Guid TermId,
    string Facet,
    string Key,
    string State,
    int Version,
    IReadOnlyList<TaxonomyTermNameV1> Names,
    Guid? MergedIntoId = null,
    IReadOnlyList<TaxonomyTermLandingV1>? Landing = null) : IIntegrationEvent;

/// <summary>One term as the internal read answers it: the same facts <see cref="TaxonomyTermChangedV1"/> carries.</summary>
/// <param name="TermId">The term.</param>
/// <param name="Facet">One of <see cref="TaxonomyFacets"/>.</param>
/// <param name="Key">Its key within its facet.</param>
/// <param name="State">One of <see cref="TaxonomyTermStates"/>.</param>
/// <param name="Version">Its version, as the event would carry it.</param>
/// <param name="Names">Its words in every locale it has them.</param>
/// <param name="MergedIntoId">The term it stands for when it is merged, as the event would carry it.</param>
/// <param name="Landing">Its hub's copy, as the event would carry it.</param>
public sealed record TaxonomyTermV1(
    Guid TermId,
    string Facet,
    string Key,
    string State,
    int Version,
    IReadOnlyList<TaxonomyTermNameV1> Names,
    Guid? MergedIntoId = null,
    IReadOnlyList<TaxonomyTermLandingV1>? Landing = null);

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

    /// <summary>
    /// Every aisle, in the catalogue's order (RP.5.4): what a shopping list groups its lines under, read by Household
    /// when it starts, beside the ingredients.
    /// </summary>
    public const string Aisles = "internal/v1/catalog/aisles";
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

    /// <summary>Every aisle Catalog knows, in its order (RP.5.4).</summary>
    /// <exception cref="HttpRequestException">Catalog answered with anything but success.</exception>
    public async Task<AislesV1> GetAislesAsync(CancellationToken cancellationToken)
    {
        var aisles = await http.GetFromJsonAsync<AislesV1>(CatalogInternalRoutes.Aisles, cancellationToken).ConfigureAwait(false);

        return aisles ?? throw new HttpRequestException("Catalog answered the aisle read with no body.");
    }
}
