namespace PantryCooks.BuildingBlocks.Analytics;

/// <summary>
/// What a field of an analytics event may hold (RP.0.11, NF-11). There is deliberately **no text kind**: a search
/// term, a review body, a note, a title or an address cannot be carried by any event, because no field can hold
/// one. A question about free text is answered with a <see cref="Count"/> or a <see cref="Flag"/> instead — a
/// search records how many terms it had, a review whether it had words.
/// </summary>
public enum AnalyticsFieldKind
{
    /// <summary>An opaque server identifier: a recipe, a grocery partner's integration record.</summary>
    Id,

    /// <summary>A whole non-negative number, bounded by the field's maximum.</summary>
    Count,

    /// <summary>A length of time in whole seconds, bounded by the field's maximum.</summary>
    Duration,

    /// <summary>Yes or no.</summary>
    Flag,

    /// <summary>One of the values the catalogue declares for the field, and nothing else.</summary>
    Choice,

    /// <summary>
    /// A configured lower-case token whose values the catalogue cannot know — an experiment's key, a variant's name
    /// — held to <see cref="AnalyticsPolicy.TokenPattern"/>: at most 40 characters of letters, digits and hyphens,
    /// so a sentence cannot ride in as one.
    /// </summary>
    Token,
}

/// <summary>
/// One field of one event. The key, the kind and (for a <see cref="AnalyticsFieldKind.Choice"/>) every value it may
/// take are declared here and nowhere else; the recorder refuses anything a field does not declare.
/// </summary>
/// <param name="Key">The field's name in the stored JSON, lower camel case.</param>
/// <param name="Kind">What it may hold.</param>
public sealed record AnalyticsField(string Key, AnalyticsFieldKind Kind)
{
    /// <summary>Whether an event without this field is refused.</summary>
    public bool Required { get; init; }

    /// <summary>Every value a <see cref="AnalyticsFieldKind.Choice"/> may take. Empty for every other kind.</summary>
    public IReadOnlyList<string> Values { get; init; } = [];

    /// <summary>The largest value a <see cref="AnalyticsFieldKind.Count"/> or <see cref="AnalyticsFieldKind.Duration"/> may carry.</summary>
    public int Max { get; init; } = AnalyticsPolicy.DefaultMaxCount;
}

/// <summary>
/// One event the funnel records: its name, the version of its field list, when a service records it, and its
/// fields. Adding an optional field is compatible; renaming one, removing one or changing its kind is a new
/// version (<c>v2</c>) declared beside this one, exactly as an integration event is
/// (<c>.claude/rules/messaging.md</c>, "Versioning").
/// </summary>
/// <param name="Name">The event's name, lower snake case: <c>recipe_viewed</c>.</param>
/// <param name="Version">The version of its field list.</param>
/// <param name="Recorded">When a service records it, for the reviewer and the record.</param>
/// <param name="Fields">Its fields, in the order the stored JSON keeps them.</param>
public sealed record AnalyticsEventDefinition(
    string Name, int Version, string Recorded, IReadOnlyList<AnalyticsField> Fields)
{
    public AnalyticsField? Field(string key) => Fields.FirstOrDefault(field => field.Key == key);
}

/// <summary>The names of the events the funnel records. A service names a constant, never a literal.</summary>
public static class AnalyticsEventNames
{
    public const string RecipeViewed = "recipe_viewed";
    public const string SearchPerformed = "search_performed";
    public const string RecipeSaved = "recipe_saved";
    public const string RecipePlanned = "recipe_planned";
    public const string ListLinesAdded = "list_lines_added";
    public const string CartHandedOff = "cart_handed_off";
    public const string CookStarted = "cook_started";
    public const string CookCompleted = "cook_completed";
    public const string RecipeSubmitted = "recipe_submitted";
    public const string RecipeAssistRequested = "recipe_assist_requested";
    public const string RecipeAssistAccepted = "recipe_assist_accepted";
    public const string ReviewSubmitted = "review_submitted";
    public const string MadeItRecorded = "made_it_recorded";
    public const string ProfileSaved = "profile_saved";
    public const string ContentReported = "content_reported";
    public const string CookBlocked = "cook_blocked";
    public const string ExperimentExposed = "experiment_exposed";
}

/// <summary>
/// Where in PantryCooks something was recorded: one closed list, shared by every event's <c>surface</c> field, so
/// the funnel's surfaces are comparable across events. A page added by a later prompt adds its value here, in the
/// same change.
/// </summary>
public static class AnalyticsSurfaces
{
    public const string Home = "home";
    public const string RecipePage = "recipe-page";
    public const string RecipeSearch = "recipe-search";
    public const string IngredientLookup = "ingredient-lookup";
    public const string Hub = "hub";
    public const string Collection = "collection";
    public const string Article = "article";
    public const string RecipeBox = "recipe-box";
    public const string Pantry = "pantry";
    public const string ShoppingList = "shopping-list";
    public const string MealPlan = "meal-plan";
    public const string CookMode = "cook-mode";
    public const string Email = "email";

    /// <summary>The guided submission form a member writes a recipe in (RP.3.5, CM-01).</summary>
    public const string Submission = "submission";

    public static readonly IReadOnlyList<string> All =
    [
        Home, RecipePage, RecipeSearch, IngredientLookup, Hub, Collection, Article, RecipeBox, Pantry,
        ShoppingList, MealPlan, CookMode, Email, Submission,
    ];
}

/// <summary>The closed value lists of the catalogue's other choices.</summary>
public static class AnalyticsChoices
{
    /// <summary>How a visitor reached a recipe. Never a referrer string, which could carry anything.</summary>
    public static readonly IReadOnlyList<string> ArrivedFrom =
        ["search", "hub", "feed", "collection", "article", "plan", "list", "direct", "external"];

    public static readonly IReadOnlyList<string> SaveActions = ["saved", "removed"];

    public static readonly IReadOnlyList<string> MealSlots = ["breakfast", "lunch", "dinner", "snack"];

    /// <summary>Why lines reached a shopping list.</summary>
    public static readonly IReadOnlyList<string> ListOrigins = ["recipe", "plan", "manual", "pantry-low"];

    public static readonly IReadOnlyList<string> SearchSorts = ["relevance", "newest", "rating", "time", "pantry"];

    /// <summary>
    /// Which kind of AI help about a draft was taken (RP.3.6).
    /// </summary>
    /// <remarks>
    /// The AI service's three kinds without their <c>recipe.</c> prefix, because a choice value is a token and a
    /// token carries no dot. Spelled out here rather than derived, as every other choice is: the catalogue names no
    /// other assembly's constants.
    /// </remarks>
    public static readonly IReadOnlyList<string> AssistKinds = ["tags", "line-parse", "nutrition"];

    /// <summary>What a member reported (CM-13, RP.3.10): the thing, not who wrote it.</summary>
    public static readonly IReadOnlyList<string> ReportSubjects = ["review", "made-it", "cook"];

    /// <summary>
    /// What they said was wrong with it (CM-13, RP.3.10). A closed list, which is the whole reason a report can be
    /// counted at all: the note a member writes is their own words and no field of any kind could hold it.
    /// </summary>
    public static readonly IReadOnlyList<string> ReportCategories = ["spam", "abuse", "unsafe", "stolen", "other"];

    /// <summary>Which way a block went (CM-13, RP.3.10).</summary>
    public static readonly IReadOnlyList<string> BlockActions = ["blocked", "unblocked"];

    /// <summary>Whether a cook's profile has a public page (CM-13, RP.3.10).</summary>
    public static readonly IReadOnlyList<string> ProfileVisibilities = ["public", "private"];
}

/// <summary>
/// Every first-party event PantryCooks records, and every field each one may carry (RP.0.11, NF-11). This is the
/// whole catalogue: the recorder refuses an event that is not here and a field this does not declare for it, so a
/// new measurement is a reviewed change to this file rather than a string at a call site.
/// </summary>
/// <remarks>
/// <para>
/// **Nothing here identifies anyone.** The subject of an event — the account it belongs to — is set by the recorder
/// from the caller's gateway token and only with that account's <c>analytics</c> consent
/// (<c>docs/architecture-decisions/rp-0-8-data-rights.md</c>, PC-47); without it the row is an anonymous count. No
/// event carries a household, an address, a name, a network address, a user agent, a URL or a diet or allergen:
/// a field can only be an id, a count, a duration, a flag, a declared choice or a configured token.
/// </para>
/// <para>
/// A field whose key reads as sensitive is refused by the catalogue's own guard test rather than left to review
/// (<see cref="IsSensitiveKey"/>).
/// </para>
/// </remarks>
public static class AnalyticsCatalogue
{
    private static readonly AnalyticsField Surface =
        new("surface", AnalyticsFieldKind.Choice) { Required = true, Values = AnalyticsSurfaces.All };

    private static readonly AnalyticsField OptionalSurface =
        new("surface", AnalyticsFieldKind.Choice) { Values = AnalyticsSurfaces.All };

    private static readonly AnalyticsField RecipeId = new("recipeId", AnalyticsFieldKind.Id) { Required = true };

    public static readonly IReadOnlyList<AnalyticsEventDefinition> All =
    [
        new(AnalyticsEventNames.RecipeViewed, 1, "A recipe page is served, by the SSR host's read or in the app.",
        [
            RecipeId,
            Surface,
            new("arrivedFrom", AnalyticsFieldKind.Choice) { Values = AnalyticsChoices.ArrivedFrom },
        ]),
        new(AnalyticsEventNames.SearchPerformed, 1, "A search or a lookup is answered. Never the words typed.",
        [
            Surface,
            new("termCount", AnalyticsFieldKind.Count) { Required = true, Max = AnalyticsPolicy.MaxTerms },
            new("filterCount", AnalyticsFieldKind.Count) { Max = AnalyticsPolicy.MaxFilters },
            new("resultCount", AnalyticsFieldKind.Count) { Required = true },
            new("pantryOnly", AnalyticsFieldKind.Flag),
            new("sort", AnalyticsFieldKind.Choice) { Values = AnalyticsChoices.SearchSorts },
        ]),
        new(AnalyticsEventNames.RecipeSaved, 1, "A recipe is saved to, or taken out of, the recipe box.",
        [
            RecipeId,
            OptionalSurface,
            new("action", AnalyticsFieldKind.Choice) { Required = true, Values = AnalyticsChoices.SaveActions },
        ]),
        new(AnalyticsEventNames.RecipePlanned, 1, "A recipe is put in a meal-plan slot.",
        [
            RecipeId,
            new("slot", AnalyticsFieldKind.Choice) { Required = true, Values = AnalyticsChoices.MealSlots },
            OptionalSurface,
        ]),
        new(AnalyticsEventNames.ListLinesAdded, 1, "Lines reach a shopping list.",
        [
            new("recipeId", AnalyticsFieldKind.Id),
            new("lineCount", AnalyticsFieldKind.Count) { Required = true, Max = AnalyticsPolicy.MaxLines },
            new("origin", AnalyticsFieldKind.Choice) { Required = true, Values = AnalyticsChoices.ListOrigins },
        ]),
        new(AnalyticsEventNames.CartHandedOff, 1, "A cart is handed to a grocery partner, who takes the payment.",
        [
            // The partner's integration record, not its name: a provider id lives in an integration record
            // (.claude/rules/external.md), and an id cannot carry words.
            new("partnerId", AnalyticsFieldKind.Id) { Required = true },
            new("lineCount", AnalyticsFieldKind.Count) { Required = true, Max = AnalyticsPolicy.MaxLines },
            new("storeChosen", AnalyticsFieldKind.Flag),
        ]),
        new(AnalyticsEventNames.CookStarted, 1, "Cook mode opens on a recipe.",
        [
            RecipeId,
            new("stepCount", AnalyticsFieldKind.Count) { Max = AnalyticsPolicy.MaxSteps },
            new("servings", AnalyticsFieldKind.Count) { Max = AnalyticsPolicy.MaxServings },
        ]),
        new(AnalyticsEventNames.CookCompleted, 1, "The last step of cook mode is done.",
        [
            RecipeId,
            new("stepCount", AnalyticsFieldKind.Count) { Max = AnalyticsPolicy.MaxSteps },
            new("durationSeconds", AnalyticsFieldKind.Duration) { Max = AnalyticsPolicy.MaxDurationSeconds },
        ]),
        new(AnalyticsEventNames.RecipeSubmitted, 1,
            "A member sends a recipe of their own for moderation (RP.3.5). Which recipe and from where; never its "
            + "title, its lines or its method, which no field may hold.",
        [
            RecipeId,
            Surface,
        ]),
        new(AnalyticsEventNames.RecipeAssistRequested, 1,
            "A member asks for one of their own drafts to be read over by a model (RP.3.6). Which recipe and how "
            + "many kinds of help were asked for; never a word of the recipe and never a word a model answered.",
        [
            RecipeId,
            new("kindCount", AnalyticsFieldKind.Count) { Max = AnalyticsPolicy.MaxAssistKinds },
        ]),
        new(AnalyticsEventNames.RecipeAssistAccepted, 1,
            "A member takes one of those proposals onto their recipe (RP.3.6). Which recipe and which kind; never "
            + "what was proposed.",
        [
            RecipeId,
            new("kind", AnalyticsFieldKind.Choice) { Required = true, Values = AnalyticsChoices.AssistKinds },
        ]),
        new(AnalyticsEventNames.ReviewSubmitted, 1, "A rating or a review is submitted, before moderation sees it.",
        [
            RecipeId,
            new("rating", AnalyticsFieldKind.Count) { Required = true, Max = AnalyticsPolicy.MaxRating },
            new("hasPhoto", AnalyticsFieldKind.Flag),
            // Whether there were words, never the words.
            new("hasText", AnalyticsFieldKind.Flag),
        ]),
        new(AnalyticsEventNames.MadeItRecorded, 1,
            "A cook says they made a recipe (CM-04, RP.3.8), before moderation sees what it shows. Which recipe, how "
            + "many photographs and whether there was a note; never the note.",
        [
            RecipeId,
            new("photoCount", AnalyticsFieldKind.Count) { Required = true, Max = AnalyticsPolicy.MaxPhotos },
            new("hasText", AnalyticsFieldKind.Flag),
        ]),
        new(AnalyticsEventNames.ProfileSaved, 1,
            "A cook writes their public profile (CM-08, RP.3.9), before moderation sees it. Whether there is a "
            + "sentence and whether there is a picture; never the name, the handle or the sentence — a handle is as "
            + "much a name as a name is, and there is no text field any of them could travel in.",
        [
            new("hasText", AnalyticsFieldKind.Flag),
            new("hasPicture", AnalyticsFieldKind.Flag),

            // Whether they asked for a public page or no page at all (CM-13, RP.3.10), where the write said so.
            // Optional, which is what makes it an additive change to a shipped event rather than a second version.
            new("visibility", AnalyticsFieldKind.Choice) { Values = AnalyticsChoices.ProfileVisibilities },
        ]),
        new(AnalyticsEventNames.ContentReported, 1,
            "A member reports a review, a check-in or a cook (CM-13, RP.3.10), which puts it back in front of a "
            + "moderator. What sort of thing and which category, both from closed lists; never the note they wrote, "
            + "never which thing it was, and never whose it was.",
        [
            new("subjectKind", AnalyticsFieldKind.Choice)
            {
                Required = true, Values = AnalyticsChoices.ReportSubjects,
            },
            new("category", AnalyticsFieldKind.Choice)
            {
                Required = true, Values = AnalyticsChoices.ReportCategories,
            },
        ]),
        new(AnalyticsEventNames.CookBlocked, 1,
            "A member blocks or unblocks a cook (CM-13, RP.3.10). Which way it went, and nothing else: not who was "
            + "blocked and not who did it beyond the subject every row already carries, because a block is a "
            + "statement about two people and only one of them asked for it.",
        [
            new("action", AnalyticsFieldKind.Choice) { Required = true, Values = AnalyticsChoices.BlockActions },
        ]),
        new(AnalyticsEventNames.ExperimentExposed, 1, "A running experiment's variant is read for a subject.",
        [
            new("experiment", AnalyticsFieldKind.Token) { Required = true },
            new("variant", AnalyticsFieldKind.Token) { Required = true },
            OptionalSurface,
        ]),
    ];

    /// <summary>The event by name, or null when the catalogue does not declare it.</summary>
    public static AnalyticsEventDefinition? Find(string? name) =>
        name is null ? null : All.FirstOrDefault(definition => definition.Name == name);

    /// <summary>
    /// Whether a field key reads as something no event may carry: a diet, an allergen, a health or medical fact,
    /// something written by a person, or anything that says who someone is. The catalogue's guard test fails on one,
    /// so a reviewer never has to catch it.
    /// </summary>
    /// <remarks>
    /// The key is split into its camel-case words and each is compared whole, so <c>termCount</c> and
    /// <c>recipeId</c> pass while <c>searchQuery</c>, <c>reviewText</c> and <c>memberName</c> do not. The kinds are
    /// the first guarantee (no field can hold text at all); this is the second, against a field that *reads* like
    /// content or like a person.
    /// <para>
    /// The guard test holds every kind but <see cref="AnalyticsFieldKind.Flag"/> to it. A flag is one bit and can
    /// carry nothing, so <c>hasText</c> — a review had words — is allowed where <c>reviewText</c> never would be.
    /// </para>
    /// </remarks>
    public static bool IsSensitiveKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return WordsOf(key).Any(word => SensitiveWords.Contains(word));
    }

    /// <summary>A camel-case key's words, lower case: <c>arrivedFrom</c> is <c>arrived</c> and <c>from</c>.</summary>
    internal static IReadOnlyList<string> WordsOf(string key)
    {
        var words = new List<string>();
        var word = new System.Text.StringBuilder();

        foreach (var character in key)
        {
            if (char.IsUpper(character) || character is '-' or '_')
            {
                if (word.Length > 0)
                {
                    words.Add(word.ToString());
                    word.Clear();
                }
            }

            if (char.IsLetterOrDigit(character))
            {
                word.Append(char.ToLowerInvariant(character));
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    private static readonly HashSet<string> SensitiveWords = new(StringComparer.Ordinal)
    {
        // Sensitive by NF-09: never recorded anywhere but Identity, Household and, per call, AI.
        "diet", "diets", "dietary", "allergen", "allergens", "allergy", "allergies", "intolerance",
        "health", "medical", "symptom", "symptoms", "religion", "religious", "pregnancy", "nutrition",
        "calorie", "calories",
        // Written by a person: no field may hold any of it, by name or by kind.
        "text", "query", "search", "note", "notes", "comment", "comments", "title", "message", "body",
        "words", "phrase", "caption", "description", "summary", "label", "content", "reason",
        // Says who someone is.
        "email", "address", "phone", "name", "username", "handle", "ip", "agent", "referrer", "url", "uri",
        "household", "member", "members", "password", "secret", "credential", "cookie", "session", "device",
    };
}
