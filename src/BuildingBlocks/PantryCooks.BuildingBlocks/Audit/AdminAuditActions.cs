using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.BuildingBlocks.Audit;

/// <summary>
/// One action the admin audit log records (RP.3.1, AD-09): what it is called, whose service does it, what kind of
/// thing it is done to, whether a reason is required, and the roles that may do it.
/// </summary>
/// <param name="Service">The service that records it, lower case, as its schema is named.</param>
/// <param name="Subject">The kind of thing acted on: <c>recipe</c>, <c>ingredient</c>, <c>tag</c>.</param>
/// <param name="Verb">What was done: <c>created</c>, <c>published</c>, <c>retired</c>.</param>
/// <param name="RequiresReason">Whether the action is refused without words from the person who took it.</param>
/// <param name="Roles">
/// The platform roles allowed to take it. An actor without one of them is an <see cref="AdminAuditContractException"/>:
/// the route's own <c>[Authorize]</c> should have refused the request first, so a row that would say otherwise is a
/// defect in the route, not something to write down.
/// </param>
public sealed record AdminAuditAction(
    string Service, string Subject, string Verb, bool RequiresReason, IReadOnlyList<string> Roles)
{
    /// <summary>The action's name on the wire and in the row: <c>recipes.recipe.published</c>.</summary>
    public string Name { get; } = $"{Service}.{Subject}.{Verb}";
}

/// <summary>
/// Every action the platform audits, declared here and nowhere else (RP.3.1, AD-09). A call site names a constant;
/// an undeclared name throws and nothing is written, so the log's vocabulary is a reviewed list rather than whatever
/// a caller spelled.
/// </summary>
/// <remarks>
/// <para>
/// Adding an action is a reviewed change to this catalogue in the change that needs it — never a literal at a call
/// site, exactly as <c>AnalyticsCatalogue</c> is (RP.0.11, PC-74). Renaming or removing one is a breaking change to
/// the read view's answers.
/// </para>
/// <para>
/// The log is append-only, so a row written under an old name stays under it. A rename therefore leaves the old
/// name readable in the view, which is why it is a breaking change rather than an edit.
/// </para>
/// </remarks>
public static class AdminAuditActions
{
    // --- Recipes (RP.1.2, RP.1.7, RP.1.8, RP.1.9) ------------------------------------------------------------
    public const string RecipeCreated = "recipes.recipe.created";
    public const string RecipeSaved = "recipes.recipe.saved";
    public const string RecipePublished = "recipes.recipe.published";
    public const string RecipeTestKitchenSet = "recipes.recipe.test-kitchen-set";
    public const string RecipeTestKitchenCleared = "recipes.recipe.test-kitchen-cleared";
    public const string IngredientLineParseConfirmed = "recipes.ingredient-line.parse-confirmed";
    public const string RecipeTagOverrideSet = "recipes.tag.override-set";
    public const string RecipeTagOverrideCleared = "recipes.tag.override-cleared";

    // --- Recipes, on a moderator's decision (RP.3.2) ---------------------------------------------------------
    public const string RecipeModerationPublished = "recipes.recipe.moderation-published";
    public const string RecipeModerationHidden = "recipes.recipe.moderation-hidden";
    public const string RecipeModerationReturned = "recipes.recipe.moderation-returned";

    // --- Community (RP.3.2) ----------------------------------------------------------------------------------
    public const string ModerationApproved = "community.moderation-item.approved";
    public const string ModerationRejected = "community.moderation-item.rejected";
    public const string ModerationChangesRequested = "community.moderation-item.changes-requested";

    // --- Editorial (AD-01, RP.4.1) ---------------------------------------------------------------------------
    public const string EditorialCreated = "editorial.item.created";
    public const string EditorialSaved = "editorial.item.saved";
    public const string EditorialSubmitted = "editorial.item.submitted";
    public const string EditorialApproved = "editorial.item.approved";
    public const string EditorialChangesRequested = "editorial.item.changes-requested";
    public const string EditorialScheduled = "editorial.item.scheduled";
    public const string EditorialUnscheduled = "editorial.item.unscheduled";
    public const string EditorialPublished = "editorial.item.published";
    public const string EditorialArchived = "editorial.item.archived";

    // --- Editorial, the test kitchen's verdict on a recipe (ED-01, RP.4.2) -----------------------------------
    public const string RecipeTestRecorded = "editorial.recipe-test.recorded";
    public const string RecipeTestWithdrawn = "editorial.recipe-test.withdrawn";

    // --- Catalog (RP.0.9) ------------------------------------------------------------------------------------
    public const string IngredientCreated = "catalog.ingredient.created";
    public const string IngredientSaved = "catalog.ingredient.saved";
    public const string IngredientMerged = "catalog.ingredient.merged";
    public const string IngredientRetired = "catalog.ingredient.retired";
    public const string IngredientReinstated = "catalog.ingredient.reinstated";

    // --- Catalog, the managed taxonomy (AD-04, RP.4.5) -------------------------------------------------------
    public const string TaxonomyTermCreated = "catalog.taxonomy-term.created";
    public const string TaxonomyTermSaved = "catalog.taxonomy-term.saved";
    public const string TaxonomyTermMerged = "catalog.taxonomy-term.merged";
    public const string TaxonomyTermRetired = "catalog.taxonomy-term.retired";
    public const string TaxonomyTermReinstated = "catalog.taxonomy-term.reinstated";

    // --- Commerce, the affiliate links (GR-09, RP.4.6) --------------------------------------------------------
    public const string AffiliateLinkCreated = "commerce.affiliate-link.created";
    public const string AffiliateLinkSaved = "commerce.affiliate-link.saved";
    public const string AffiliateLinkTurnedOff = "commerce.affiliate-link.turned-off";
    public const string AffiliateLinkTurnedOn = "commerce.affiliate-link.turned-on";

    /// <summary>
    /// What a row says took the action, where it was not a person in a role: the service itself, as a background job
    /// of its own seeding or sweeping (RP.3.1). Written <c>service:&lt;name&gt;</c>, which no platform role can be
    /// mistaken for, with no account — because there was none.
    /// </summary>
    public const string ServiceActorPrefix = "service:";

    /// <summary>The role a row carries for an action the service took as itself.</summary>
    public static string ServiceActor(string service) => ServiceActorPrefix + service.ToLowerInvariant();

    /// <summary>The subjects an action is about, as a row names the kind of thing it acted on.</summary>
    public static class Subjects
    {
        public const string Recipe = "recipe";
        public const string IngredientLine = "ingredient-line";
        public const string Tag = "tag";
        public const string Ingredient = "ingredient";

        /// <summary>One managed taxonomy term and its hub's copy (AD-04, RP.4.5): a cuisine, an occasion.</summary>
        public const string TaxonomyTerm = "taxonomy-term";

        /// <summary>One thing in the moderation queue (RP.3.2): a submission, a review, a photograph, a report.</summary>
        public const string ModerationItem = "moderation-item";

        /// <summary>
        /// One piece of editorial content in the CMS workflow (AD-01, RP.4.1): an article, a curated menu, a hub's
        /// landing copy, a newsletter issue. One subject for all of them, because all of them move through one
        /// workflow.
        /// </summary>
        public const string EditorialItem = "item";

        /// <summary>
        /// The test kitchen's verdict on one recipe (ED-01, RP.4.2). Editorial's own subject, not Recipes': the
        /// kitchen records what it found, and the recipe it is about belongs to another service, which records its
        /// own change under <c>recipes.recipe.test-kitchen-set</c> when the verdict reaches it.
        /// </summary>
        public const string RecipeTest = "recipe-test";

        /// <summary>One affiliate link (GR-09, RP.4.6): a product at a shop, for a piece of equipment or an ingredient.</summary>
        public const string AffiliateLink = "affiliate-link";
    }

    private static readonly string[] Editor = [PlatformRoleNames.Editor];
    private static readonly string[] TestKitchen = [PlatformRoleNames.TestKitchen];
    private static readonly string[] Moderator = [PlatformRoleNames.Moderator];

    // The editorial desk's own roles (AD-01, RP.4.1). Writing is a writer's or an editor's; reviewing is an
    // editor's; scheduling, publishing and archiving are a publisher's. None implies another, which is what the
    // separation of the four roles is for, so each action names exactly the roles that may take it.
    private static readonly string[] WriterOrEditor = [PlatformRoleNames.Writer, PlatformRoleNames.Editor];
    private static readonly string[] Publisher = [PlatformRoleNames.Publisher];

    /// <summary>Every declared action, by name.</summary>
    public static IReadOnlyDictionary<string, AdminAuditAction> All { get; } = new[]
    {
        new AdminAuditAction("recipes", Subjects.Recipe, "created", RequiresReason: false, Editor),
        new AdminAuditAction("recipes", Subjects.Recipe, "saved", RequiresReason: false, Editor),
        new AdminAuditAction("recipes", Subjects.Recipe, "published", RequiresReason: false, Editor),
        // What the test kitchen's verdict did to a recipe. Recorded by Recipes as the service since RP.4.2, because
        // the verdict now reaches it as Editorial's `RecipeTested` and the recipe's own mark is Recipes' to change —
        // exactly as a moderator's decision is recorded below. The person who tested it is named in Editorial's log,
        // under `editorial.recipe-test.recorded`. The roles stay declared for the rows RP.1.7's interim route wrote
        // while a tester asked for the mark directly (PC-138).
        new AdminAuditAction("recipes", Subjects.Recipe, "test-kitchen-set", RequiresReason: false, TestKitchen),
        new AdminAuditAction("recipes", Subjects.Recipe, "test-kitchen-cleared", RequiresReason: false, TestKitchen),
        new AdminAuditAction("recipes", Subjects.IngredientLine, "parse-confirmed", RequiresReason: false, Editor),

        // A tag override is the one action whose reason the route already demands (RP.1.9, PC-151), and the one the
        // log inherited rows for: PC-152's interim record is these two names.
        new AdminAuditAction("recipes", Subjects.Tag, "override-set", RequiresReason: true, Moderator),
        new AdminAuditAction("recipes", Subjects.Tag, "override-cleared", RequiresReason: true, Moderator),

        // What a moderator's decision did to a recipe (RP.3.2): Recipes records its own transition, as the service,
        // because the decision reaches it as a message and the recipe's state is Recipes' to change. The reason is
        // Community's and does not travel on the event, so none is required here.
        new AdminAuditAction("recipes", Subjects.Recipe, "moderation-published", RequiresReason: false, Moderator),
        new AdminAuditAction("recipes", Subjects.Recipe, "moderation-hidden", RequiresReason: false, Moderator),
        new AdminAuditAction("recipes", Subjects.Recipe, "moderation-returned", RequiresReason: false, Moderator),

        // Every moderation decision is a person's and is written down (AD-02, RP.3.2). A refusal and a request for
        // changes are shown to the author, so each says why in the moderator's own words; an approval needs no
        // justifying (PC-258).
        new AdminAuditAction("community", Subjects.ModerationItem, "approved", RequiresReason: false, Moderator),
        new AdminAuditAction("community", Subjects.ModerationItem, "rejected", RequiresReason: true, Moderator),
        new AdminAuditAction("community", Subjects.ModerationItem, "changes-requested", RequiresReason: true, Moderator),

        // The editorial workflow (AD-01, RP.4.1): every transition is a person's and is written down, except the one
        // nobody asks for — the Worker publishing a piece when its scheduled instant arrives, which is recorded under
        // `published` as `service:editorial` with no actor, because the same thing happened to the piece and what
        // differs is who did it.
        //
        // Only sending a piece back requires words, and for the same reason a refused submission does (PC-258): its
        // writer reads them, and "changes requested" with no changes named is a piece nobody knows how to fix.
        new AdminAuditAction("editorial", Subjects.EditorialItem, "created", RequiresReason: false, WriterOrEditor),
        new AdminAuditAction("editorial", Subjects.EditorialItem, "saved", RequiresReason: false, WriterOrEditor),
        new AdminAuditAction("editorial", Subjects.EditorialItem, "submitted", RequiresReason: false, WriterOrEditor),
        new AdminAuditAction("editorial", Subjects.EditorialItem, "approved", RequiresReason: false, Editor),
        new AdminAuditAction("editorial", Subjects.EditorialItem, "changes-requested", RequiresReason: true, Editor),
        new AdminAuditAction("editorial", Subjects.EditorialItem, "scheduled", RequiresReason: false, Publisher),
        new AdminAuditAction("editorial", Subjects.EditorialItem, "unscheduled", RequiresReason: false, Publisher),
        new AdminAuditAction("editorial", Subjects.EditorialItem, "published", RequiresReason: false, Publisher),
        new AdminAuditAction("editorial", Subjects.EditorialItem, "archived", RequiresReason: false, Publisher),

        // The test kitchen's own two actions (ED-01, RP.4.2), which are what RP.4.1 left the fourth role without.
        // Neither takes words: the notes are the verdict itself and are kept on the test, where a cook reads them,
        // rather than in a log an account's erasure clears the actor from.
        new AdminAuditAction("editorial", Subjects.RecipeTest, "recorded", RequiresReason: false, TestKitchen),
        new AdminAuditAction("editorial", Subjects.RecipeTest, "withdrawn", RequiresReason: false, TestKitchen),

        // Catalog's editor routes take no reason today, so none is required of them: RP.3.1 records who changed an
        // ingredient (PC-62), it does not change what those routes accept.
        new AdminAuditAction("catalog", Subjects.Ingredient, "created", RequiresReason: false, Editor),
        new AdminAuditAction("catalog", Subjects.Ingredient, "saved", RequiresReason: false, Editor),
        new AdminAuditAction("catalog", Subjects.Ingredient, "merged", RequiresReason: false, Editor),
        new AdminAuditAction("catalog", Subjects.Ingredient, "retired", RequiresReason: false, Editor),
        new AdminAuditAction("catalog", Subjects.Ingredient, "reinstated", RequiresReason: false, Editor),

        // The taxonomy's five (AD-04, RP.4.5), which RP.3.1 left for the first route that could change a term. A
        // rename and a change of a hub's words are one `saved`: they are one save.
        new AdminAuditAction("catalog", Subjects.TaxonomyTerm, "created", RequiresReason: false, Editor),
        new AdminAuditAction("catalog", Subjects.TaxonomyTerm, "saved", RequiresReason: false, Editor),
        new AdminAuditAction("catalog", Subjects.TaxonomyTerm, "merged", RequiresReason: false, Editor),
        new AdminAuditAction("catalog", Subjects.TaxonomyTerm, "retired", RequiresReason: false, Editor),
        new AdminAuditAction("catalog", Subjects.TaxonomyTerm, "reinstated", RequiresReason: false, Editor),

        // The affiliate links (GR-09, RP.4.6): what earns the site money on somebody else's recipe, so who put each one
        // there is written down. An editor's, by the owner's decision (PC-397).
        new AdminAuditAction("commerce", Subjects.AffiliateLink, "created", RequiresReason: false, Editor),
        new AdminAuditAction("commerce", Subjects.AffiliateLink, "saved", RequiresReason: false, Editor),
        new AdminAuditAction("commerce", Subjects.AffiliateLink, "turned-off", RequiresReason: false, Editor),
        new AdminAuditAction("commerce", Subjects.AffiliateLink, "turned-on", RequiresReason: false, Editor),
    }.ToDictionary(action => action.Name, StringComparer.Ordinal);

    /// <summary>The declared action, or null when the catalogue does not know the name.</summary>
    public static AdminAuditAction? Of(string? name) =>
        name is not null && All.TryGetValue(name, out var action) ? action : null;

    /// <summary>Every action one service records, by name, for its own read view and its tests.</summary>
    public static IReadOnlyList<AdminAuditAction> For(string service) =>
        [.. All.Values.Where(action => string.Equals(action.Service, service, StringComparison.OrdinalIgnoreCase))
            .OrderBy(action => action.Name, StringComparer.Ordinal)];
}
