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

/// <summary>
/// How a recipe measures an ingredient (RP.2.2, PC-235): what decides whether an amount of it is shown as a weight or a
/// volume in the other measuring system. An ingredient with no answer is measured by volume in metric and stays a
/// weight in US units.
/// </summary>
public static class IngredientMeasures
{
    /// <summary>Weighed in metric — flour, sugar, cocoa — and measured in cups in US units.</summary>
    public const string Weighed = "weighed";

    /// <summary>Measured by volume in both systems — butter, oats, nuts, rice: millilitres in metric, cups in US units.</summary>
    public const string ByVolume = "by-volume";

    /// <summary>A liquid, poured and measured by volume — milk, oil, broth: millilitres in metric, cups in US units.</summary>
    public const string Poured = "poured";

    public static IReadOnlyList<string> All { get; } = [Weighed, ByVolume, Poured];
}

/// <summary>
/// How heavy a volume of the ingredient is, as Catalog's editor entered it (PC-56): <paramref name="Grams"/> for
/// <paramref name="Amount"/> of the volume unit <paramref name="Unit"/> — "125 g per 1 cup" — and the grams per
/// millilitre worked out from it. A consumer converting by it uses the entered figures, so 1 cup of flour is exactly the
/// 125 g the citation says.
/// </summary>
public sealed record IngredientDensityV1(decimal Grams, decimal Amount, string Unit, decimal GramsPerMillilitre);

/// <summary>
/// What a consumer needs to show an amount of the ingredient in the other measuring system (RP.2.2): its density, or
/// null when Catalog has none, and how a recipe measures it — one of <see cref="IngredientMeasures"/>, or null for no
/// answer.
/// </summary>
public sealed record IngredientMeasuresV1(IngredientDensityV1? Density, string? Measure);

/// <summary>What one of an ingredient's words is to it, in the order a word is kept when two share a form.</summary>
public static class IngredientWordKinds
{
    public const string Name = "name";

    public const string NamePlural = "name-plural";

    public const string Synonym = "synonym";

    public const string SynonymPlural = "synonym-plural";
}

/// <summary>
/// What a canonical ingredient is known to be (RP.1.9): the nine major food allergens and the diets an ingredient is
/// answered for. Published vocabulary, carried by <see cref="IngredientChangedV1"/>. A key a consumer does not know is
/// kept and read as nothing known — never as "free of" or "suitable" (<c>.claude/rules/messaging.md</c>).
/// </summary>
public static class IngredientFacts
{
    /// <summary>The nine major food allergens of FD&amp;C Act §201(qq), Catalog's keys.</summary>
    public static IReadOnlyList<string> Allergens { get; } =
        ["milk", "eggs", "fish", "crustacean-shellfish", "tree-nuts", "peanuts", "wheat", "soybeans", "sesame"];

    /// <summary>
    /// The diets an ingredient is answered for. Dairy-free is not among them: it is the milk allergen's answer, so
    /// the two cannot disagree. Low-carb, keto and the rest depend on amounts, not on what an ingredient is.
    /// </summary>
    public static IReadOnlyList<string> Diets { get; } = ["vegetarian", "vegan", "gluten-free"];

    /// <summary>The ingredient is, or is made from, the allergen.</summary>
    public const string Contains = "contains";

    /// <summary>A person reviewed it and it is not made from the allergen. Cross-contact is not assessed.</summary>
    public const string DoesNotContain = "does-not-contain";

    /// <summary>A person reviewed it and it suits the diet.</summary>
    public const string Suitable = "suitable";

    /// <summary>A person reviewed it, or the law says, and it does not suit the diet.</summary>
    public const string NotSuitable = "not-suitable";
}

/// <summary>An answer about one allergen. An allergen with no answer is not listed, and is not confirmed.</summary>
/// <param name="Allergen">One of <see cref="IngredientFacts.Allergens"/>.</param>
/// <param name="Status"><see cref="IngredientFacts.Contains"/> or <see cref="IngredientFacts.DoesNotContain"/>.</param>
public sealed record IngredientAllergenV1(string Allergen, string Status);

/// <summary>An answer about one diet. A diet with no answer is not listed, and is not confirmed.</summary>
/// <param name="Diet">One of <see cref="IngredientFacts.Diets"/>.</param>
/// <param name="Status"><see cref="IngredientFacts.Suitable"/> or <see cref="IngredientFacts.NotSuitable"/>.</param>
public sealed record IngredientDietV1(string Diet, string Status);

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
/// <paramref name="Allergens"/> and <paramref name="Diets"/> arrived with RP.1.9 as optional fields: a message without
/// them (null) says nothing about them, which a consumer reads as nothing known. <paramref name="Measures"/> arrived
/// with RP.2.2 the same way: null from an older producer, and always an object, its parts null when unknown, from a
/// newer one. <paramref name="Aisle"/> arrived with RP.5.4: the key of the aisle a shopping list puts it in, null when an
/// editor has not placed it (which a list reads as "other"). Nutrition links are not carried yet.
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
/// <param name="Allergens">Every allergen answered for it (RP.1.9); one not listed is not confirmed. Null from an older producer.</param>
/// <param name="Diets">Every diet answered for it (RP.1.9); one not listed is not confirmed. Null from an older producer.</param>
/// <param name="Measures">Its density and how a recipe measures it (RP.2.2). Null from an older producer.</param>
/// <param name="Aisle">
/// The aisle a shopping list puts it in (RP.5.4), one of <see cref="CatalogInternalRoutes.Aisles"/>' keys; null when it
/// has none, from an older producer, and for a merged ingredient, whose survivor's aisle is the one that counts.
/// </param>
[IntegrationEvent("Catalog.IngredientChanged", 1)]
public sealed record IngredientChangedV1(
    Guid IngredientId,
    string Key,
    string State,
    Guid? MergedIntoId,
    int Version,
    IReadOnlyList<IngredientNameV1> Names,
    IReadOnlyList<IngredientWordV1> Words,
    IReadOnlyList<IngredientAllergenV1>? Allergens = null,
    IReadOnlyList<IngredientDietV1>? Diets = null,
    IngredientMeasuresV1? Measures = null,
    string? Aisle = null) : IIntegrationEvent;

/// <summary>One ingredient as the internal read answers it: the same facts <see cref="IngredientChangedV1"/> carries.</summary>
public sealed record IngredientV1(
    Guid IngredientId,
    string Key,
    string State,
    Guid? MergedIntoId,
    int Version,
    IReadOnlyList<IngredientNameV1> Names,
    IReadOnlyList<IngredientWordV1> Words,
    IReadOnlyList<IngredientAllergenV1>? Allergens = null,
    IReadOnlyList<IngredientDietV1>? Diets = null,
    IngredientMeasuresV1? Measures = null,
    string? Aisle = null);

/// <summary>One aisle of a shop, as Catalog names it (RP.5.4).</summary>
/// <param name="Key">"dairy-eggs": what an ingredient's <c>Aisle</c> names, chosen once and never changed.</param>
/// <param name="Name">"Dairy and eggs", in the catalogue's default locale.</param>
/// <param name="Position">Its place in the catalogue's own order, from 0; "other" is last.</param>
public sealed record AisleV1(string Key, string Name, int Position);

/// <summary>Every aisle Catalog knows, in its own order: the order a list uses when no store has another (RP.5.4).</summary>
public sealed record AislesV1(IReadOnlyList<AisleV1> Aisles);

/// <summary>One page of every ingredient Catalog holds, in key order.</summary>
/// <param name="Ingredients">The ingredients on this page, in every state.</param>
/// <param name="NextAfter">The key to ask after for the next page, or null on the last.</param>
public sealed record IngredientsPageV1(IReadOnlyList<IngredientV1> Ingredients, string? NextAfter);
