namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// An exact positive amount as a request carries it (RP.1.8, PC-142): numerator over denominator, the family schema's
/// <c>rational</c>. 1½ is 3 over 2. A fraction not in lowest terms is reduced, so 2 over 4 is kept as 1 over 2.
/// </summary>
/// <param name="Numerator">From 1 to 1,000,000,000.</param>
/// <param name="Denominator">From 1 to 1,000,000,000.</param>
public sealed record RecipeRationalViewModel(long? Numerator = null, long? Denominator = null);

/// <summary>
/// An amount as a request carries it: structured, never a string the server must read (the API's rule for
/// quantities). <c>amount</c> takes <paramref name="Value"/>; <c>range</c> takes <paramref name="Low"/> and a greater
/// <paramref name="High"/>; <c>to-taste</c> takes neither, and only an ingredient line may be to taste.
/// </summary>
/// <param name="Kind"><c>amount</c>, <c>range</c> or <c>to-taste</c>.</param>
/// <param name="Value">The amount.</param>
/// <param name="Low">A range's low.</param>
/// <param name="High">A range's high, greater than its low.</param>
public sealed record RecipeQuantityViewModel(
    string? Kind = null,
    RecipeRationalViewModel? Value = null,
    RecipeRationalViewModel? Low = null,
    RecipeRationalViewModel? High = null);

/// <summary>
/// The measured batch a recipe makes (RC-05's third part of a yield, deferred to RP.1.8 by PC-124): "2 loaves",
/// "22–26 cookies" as an amount and what it is counted in.
/// </summary>
/// <param name="Quantity">An amount or a range; required, and never to taste.</param>
/// <param name="Unit">One of Catalog's unit keys — <c>cup</c>, <c>g</c> — or null for a count of things.</param>
/// <param name="UnitText">The author's word for what is counted — "loaves", "cookies" — at most 50 characters.</param>
public sealed record RecipeYieldBatchViewModel(
    RecipeQuantityViewModel? Quantity = null, string? Unit = null, string? UnitText = null);

/// <summary>
/// A person's reading of one ingredient line (RP.1.8, PC-145): the parse as it should be, replacing the parser's.
/// Kept until the line's text changes. Every field is the whole answer, so one left out is cleared — a person who
/// says a line names no ingredient ("6-inch wooden skewers") sends none.
/// </summary>
/// <param name="Version">The recipe's version, as read.</param>
/// <param name="Quantity">The amount, or null when the line gives none in structure.</param>
/// <param name="Unit">One of Catalog's unit keys, or null.</param>
/// <param name="UnitText">The author's word for the unit, at most 50 characters, or null.</param>
/// <param name="Ingredient">A canonical ingredient's key — <c>red-onion</c> — that is offered now, or null.</param>
/// <param name="Item">The ingredient as the author named it, at most 200 characters, or null.</param>
/// <param name="Preparation">What else the author said about it, at most 200 characters, or null.</param>
/// <param name="Optional">Whether the line is optional; left out is not.</param>
public sealed record ConfirmIngredientLineViewModel(
    int Version,
    RecipeQuantityViewModel? Quantity = null,
    string? Unit = null,
    string? UnitText = null,
    string? Ingredient = null,
    string? Item = null,
    string? Preparation = null,
    bool? Optional = null);

/// <summary>An exact positive amount as the server answers it, in lowest terms.</summary>
public sealed record RecipeRationalServiceModel(long Numerator, long Denominator);

/// <summary>
/// An amount as the server answers it (RP.1.8): structured, and with the words a cook reads already written, so a
/// page renders <paramref name="Display"/> and does no arithmetic of its own.
/// </summary>
/// <param name="Kind"><c>amount</c>, <c>range</c> or <c>to-taste</c>.</param>
/// <param name="Value">The amount, for <c>amount</c>.</param>
/// <param name="Low">The low, for <c>range</c>.</param>
/// <param name="High">The high, for <c>range</c>.</param>
/// <param name="Display">"1 1/2", "2–3", "to taste".</param>
public sealed record RecipeQuantityServiceModel(
    string Kind,
    RecipeRationalServiceModel? Value,
    RecipeRationalServiceModel? Low,
    RecipeRationalServiceModel? High,
    string Display);

/// <summary>The canonical ingredient a line names, as a page shows it.</summary>
/// <param name="Key">Its key — the survivor's, when Catalog has merged it into another.</param>
/// <param name="Name">Its name.</param>
public sealed record RecipeIngredientRefServiceModel(string Key, string Name);

/// <summary>
/// What an ingredient line is, in structure, beside its text (RP.1.8, RC-02): the family schema's parsed line. Only
/// a line whose parse is <c>parsed</c> or <c>confirmed</c> carries one on a public read; the text is the authority
/// either way.
/// </summary>
/// <param name="Quantity">The amount, or null when the line gives none in structure.</param>
/// <param name="Unit">Catalog's unit key, or null.</param>
/// <param name="UnitText">The author's word for the unit, or null.</param>
/// <param name="Ingredient">The canonical ingredient, or null when none in the catalogue is the item.</param>
/// <param name="Item">The ingredient as the author named it, or null.</param>
/// <param name="Preparation">What else the author said about it, or null.</param>
/// <param name="Optional">Whether the author marked it optional.</param>
public sealed record RecipeLineStructureServiceModel(
    RecipeQuantityServiceModel? Quantity,
    string? Unit,
    string? UnitText,
    RecipeIngredientRefServiceModel? Ingredient,
    string? Item,
    string? Preparation,
    bool Optional);

/// <summary>
/// A line's parse as its editors see it (RP.1.8): the structure, how sure the parser was and why, whatever the state.
/// </summary>
/// <param name="Status">
/// <c>parsed</c> (used without a person), <c>needs-review</c> (in the review queue), <c>confirmed</c> (a person's) or
/// <c>unparsed</c> (written before RP.1.8; the next save parses it).
/// </param>
/// <param name="Confidence">0–100, or null when unparsed. A person's confirmation is 100.</param>
/// <param name="Reasons">What lowered the confidence, as codes — <c>no-ingredient</c>, <c>modifiers-dropped</c>.</param>
/// <param name="ParserVersion">The grammar that made it, or null for a person's and an unparsed line.</param>
/// <param name="ParsedAt">When it was made, or null.</param>
/// <param name="Structure">The line in structure; null when unparsed.</param>
public sealed record RecipeLineParseServiceModel(
    string Status,
    int? Confidence,
    IReadOnlyList<string> Reasons,
    string? ParserVersion,
    DateTimeOffset? ParsedAt,
    RecipeLineStructureServiceModel? Structure);

/// <summary>One ingredient line as its editors see it: the author's text and the parse beside it.</summary>
/// <param name="Id">The line, to name on the next save to keep it and its confirmation.</param>
/// <param name="Text">The line as its author wrote it.</param>
/// <param name="Parse">What the parser, or a person, made of it.</param>
public sealed record AdminRecipeIngredientLineServiceModel(Guid Id, string Text, RecipeLineParseServiceModel Parse);

/// <summary>The measured batch a recipe makes, as the server answers it.</summary>
/// <param name="Quantity">An amount or a range.</param>
/// <param name="Unit">Catalog's unit key, or null for a count of things.</param>
/// <param name="UnitText">The author's word for what is counted, or null.</param>
public sealed record RecipeYieldBatchServiceModel(RecipeQuantityServiceModel Quantity, string? Unit, string? UnitText);

/// <summary>One line in the editors' review queue (RP.1.8, PC-145), with the recipe it is in and that recipe's version.</summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="RecipeSlug">Its current slug.</param>
/// <param name="RecipeTitle">Its title.</param>
/// <param name="RecipeVersion">The version to name when confirming the line.</param>
/// <param name="LineId">The line.</param>
/// <param name="Text">The line as its author wrote it.</param>
/// <param name="Parse">What the parser made of it, and why it was not sure.</param>
public sealed record AdminLineReviewServiceModel(
    Guid RecipeId,
    string RecipeSlug,
    string RecipeTitle,
    int RecipeVersion,
    Guid LineId,
    string Text,
    RecipeLineParseServiceModel Parse);

/// <summary>A page of the review queue, oldest line first; <see cref="NextCursor"/> is null on the last.</summary>
public sealed record AdminLineReviewPageServiceModel(IReadOnlyList<AdminLineReviewServiceModel> Items, string? NextCursor);
