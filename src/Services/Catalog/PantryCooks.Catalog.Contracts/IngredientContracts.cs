using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Catalog.Contracts;

/// <summary>Where a canonical ingredient is in its life (RP.0.9, PC-59): published vocabulary, carried by its event.</summary>
/// <remarks>
/// A state a consumer has not been taught is treated as one that offers nothing, which is the safe reading of a word
/// it does not know (<c>.claude/rules/messaging.md</c>, "Versioning").
/// </remarks>
public static class IngredientStates
{
    /// <summary>Offered: its words mean it.</summary>
    public const string Active = "active";

    /// <summary>No longer offered. Its words are reserved and match nothing; a record that names it still reads it.</summary>
    public const string Retired = "retired";

    /// <summary>A duplicate: it answers as the ingredient it was merged into, and has no words of its own.</summary>
    public const string Merged = "merged";
}

/// <summary>What one of an ingredient's words is to it, in the order a word is kept when two share a form.</summary>
public static class IngredientWordKinds
{
    public const string Name = "name";

    public const string NamePlural = "name-plural";

    public const string Synonym = "synonym";

    public const string SynonymPlural = "synonym-plural";
}

/// <summary>An ingredient's name in one locale, as an editor wrote it.</summary>
/// <param name="Locale">A BCP 47 tag the catalogue serves: <c>en-US</c>.</param>
/// <param name="Singular">"red onion".</param>
/// <param name="Plural">"red onions", or null for a mass noun such as flour.</param>
public sealed record IngredientNameV1(string Locale, string Singular, string? Plural);

/// <summary>
/// One word that means the ingredient, in its <b>matching form</b> — <c>BuildingBlocks.Text.MatchingForm</c>: lower
/// case, no accents, punctuation a space — which is what a consumer compares its own text with after putting that
/// text in the same form.
/// </summary>
/// <param name="Locale">The locale the word is in.</param>
/// <param name="Form">The word in its matching form: "confectioners sugar", "half and half".</param>
/// <param name="Kind">One of <see cref="IngredientWordKinds"/>.</param>
public sealed record IngredientWordV1(string Locale, string Form, string Kind);

/// <summary>
/// A canonical ingredient was created or changed — edited, retired, reinstated, merged, or the survivor of a merge
/// (RP.1.8, PC-141; designed in RP.0.9's PC-60): the ingredient's identity and its words as they now stand, so a
/// consumer's projection is written from this message alone. Published from Catalog's outbox in the same transaction
/// as the change.
/// </summary>
/// <remarks>
/// <para>
/// Platform reference data: nothing here is anyone's, and there is no account or household in the envelope.
/// </para>
/// <para>
/// <paramref name="Version"/> rises with every change to the ingredient, so a consumer applies the message only when
/// it is newer than what it holds, whatever order deliveries arrive in — and the backfill read
/// (<see cref="CatalogInternalRoutes.Ingredients"/>) is applied by the same rule, since it carries the version too.
/// </para>
/// <para>
/// <b>Not carried yet</b>: allergens, density, aisle and nutrition links. Their first consumer (RP.1.9's diet and
/// allergen tags, RP.2.2's conversion) adds them as optional fields, which is a compatible change.
/// </para>
/// <para>
/// One word means one ingredient at most in Catalog at any instant, but a consumer applying two ingredients'
/// messages in a different order than they were written can briefly hold one word under both — a merge hands the
/// source's words to the target. A consumer that finds a word under two active ingredients treats it as meaning
/// neither until the later message arrives.
/// </para>
/// </remarks>
/// <param name="IngredientId">The ingredient: what a consumer stores, and what never changes.</param>
/// <param name="Key">Its key — <c>red-onion</c> — chosen once and never changed.</param>
/// <param name="State">One of <see cref="IngredientStates"/>.</param>
/// <param name="MergedIntoId">The ingredient a merged one answers as; null unless the state is merged.</param>
/// <param name="Version">The ingredient's version, rising with each change.</param>
/// <param name="Names">Its name in every locale it has one; empty only for a merged ingredient's history.</param>
/// <param name="Words">
/// Every word that means it, each once, in its matching form. Empty for a merged ingredient, whose words went to the
/// survivor.
/// </param>
[IntegrationEvent("Catalog.IngredientChanged", 1)]
public sealed record IngredientChangedV1(
    Guid IngredientId,
    string Key,
    string State,
    Guid? MergedIntoId,
    int Version,
    IReadOnlyList<IngredientNameV1> Names,
    IReadOnlyList<IngredientWordV1> Words) : IIntegrationEvent;

/// <summary>One ingredient as the internal read answers it: the same facts <see cref="IngredientChangedV1"/> carries.</summary>
public sealed record IngredientV1(
    Guid IngredientId,
    string Key,
    string State,
    Guid? MergedIntoId,
    int Version,
    IReadOnlyList<IngredientNameV1> Names,
    IReadOnlyList<IngredientWordV1> Words);

/// <summary>One page of every ingredient Catalog holds, in key order.</summary>
/// <param name="Ingredients">The ingredients on this page, in every state.</param>
/// <param name="NextAfter">The key to ask after for the next page, or null on the last.</param>
public sealed record IngredientsPageV1(IReadOnlyList<IngredientV1> Ingredients, string? NextAfter);
