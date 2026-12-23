using System.Globalization;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Pictures;
using PantryCooks.Recipes.Domain.Managers.Scaling;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// A recipe as a caller is told about it. The <c>srcset</c> is written here, on the server: a page renders the
/// server's figures and computes none of its own (<c>.claude/rules/frontend.md</c>).
/// </summary>
internal static class RecipeMapping
{
    /// <summary>
    /// The order a <c>&lt;picture&gt;</c> offers its sources in — AVIF first, JPEG last — so each browser takes the
    /// best it reads. Named here rather than read from Media, which publishes a format's name and not its rank.
    /// </summary>
    private static readonly string[] FormatOrder = ["avif", "webp", "jpeg"];

    /// <summary>
    /// A recipe as a visitor's page is served it, scaled to <paramref name="servings"/> when that is given and the
    /// recipe says how many it serves (RP.2.1, CK-01).
    /// </summary>
    /// <remarks>
    /// The count the recipe already serves is not scaled at all: its author's text is right as it stands, and
    /// rounding it would only move "1 1/2 lb" to some other figure for nothing (PC-231).
    /// </remarks>
    /// <remarks>
    /// Given <paramref name="units"/>, every line written in the other measuring system is shown in that one (RP.2.2);
    /// a line already in it, a spoon in metric and a count are left as written.
    /// </remarks>
    public static RecipeServiceModel ToPublicModel(
        RecipeRecord recipe, string? redirectedFromSlug, int? servings = null, string? units = null)
    {
        var scaling = Scaling(recipe.Facts.Servings, servings);
        var factor = scaling is null || scaling.Servings == scaling.RecipeServings
            ? Exact.One
            : RecipeScaler.Factor(scaling.Servings, scaling.RecipeServings);

        return PublicModel(recipe, redirectedFromSlug, scaling, factor, new RecipeUnitsServiceModel(Written(recipe), units, MeasureConversion.Version));
    }

    /// <summary>
    /// The system most of the recipe's measured lines are written in (RP.2.2): metric when more of its trusted lines are
    /// in grams, kilograms, millilitres or litres than in US units; otherwise US — the launch market (NF-12) — which is
    /// also the answer for a recipe of spoons and counts, which belong to both.
    /// </summary>
    private static string Written(RecipeRecord recipe)
    {
        var systems = recipe.Lines
            .Where(line => line.Parse is { } parse && ParseStatuses.IsTrusted(parse.Parse.Status))
            .Select(line => MeasureConversion.SystemOf(line.Parse!.Parse.UnitKey))
            .ToList();

        return systems.Count(system => system == MeasuringSystems.Metric) > systems.Count(system => system == MeasuringSystems.Us)
            ? MeasuringSystems.Metric
            : MeasuringSystems.Us;
    }

    private static RecipeScalingServiceModel? Scaling(int? recipeServings, int? servings)
    {
        if (recipeServings is not { } from || servings is not { } to)
        {
            return null;
        }

        var factor = RecipeScaler.Factor(to, from);
        return new RecipeScalingServiceModel(
            to, from, new RecipeRationalServiceModel(factor.Numerator, factor.Denominator), KitchenRounding.Version);
    }

    private static RecipeServiceModel PublicModel(
        RecipeRecord recipe,
        string? redirectedFromSlug,
        RecipeScalingServiceModel? scaling,
        Exact factor,
        RecipeUnitsServiceModel units) => new(
        recipe.Id,
        recipe.Slug,
        redirectedFromSlug,
        recipe.Title,
        recipe.Summary,
        Times(recipe.Facts),
        Yield(recipe.Facts),
        recipe.Facts.Difficulty,
        PublicTaxonomy(recipe.Terms),
        recipe.Source,
        TestKitchen(recipe.TestedAt, recipe.TesterNotes),
        ToPicture(recipe.HeroPicture),
        [.. recipe.Gallery.Select(picture => ToPicture(picture)!)],
        [.. recipe.IngredientGroups.Select((group, index) => new RecipeIngredientGroupServiceModel(
            group.Id, Heading(group.Name, recipe.IngredientGroups.Count), Lines(group.Lines, factor, units.Asked, recipe.IngredientFacts)))],
        [.. Numbered(recipe.StepGroups).Select(numbered => new RecipeStepGroupServiceModel(
            numbered.Group.Id, Heading(numbered.Group.Name, recipe.StepGroups.Count), numbered.Steps))],
        recipe.PublishedAt,
        recipe.UpdatedAt,
        PublicTags(recipe),
        scaling,
        units);

    public static AdminRecipeSummaryServiceModel ToSummaryModel(RecipeSummaryRecord recipe) => new(
        recipe.Id, recipe.Slug, recipe.Title, recipe.Status, recipe.HasHeroPicture, recipe.UpdatedAt);

    public static AdminRecipeServiceModel ToAdminModel(
        RecipeRecord recipe, IReadOnlyList<RecipeWarningServiceModel>? warnings = null) => new(
        recipe.Id,
        recipe.Slug,
        recipe.RetiredSlugs,
        recipe.Title,
        recipe.Summary,
        recipe.Status,
        recipe.Version,
        Times(recipe.Facts),
        Yield(recipe.Facts),
        recipe.Facts.Difficulty,
        AdminTaxonomy(recipe.Terms),
        recipe.AuthorAccountId,
        recipe.Source,
        TestKitchen(recipe.TestedAt, recipe.TesterNotes),
        ToPicture(recipe.HeroPicture),
        [.. recipe.Gallery.Select(picture => ToPicture(picture)!)],
        [.. recipe.IngredientGroups.Select(group => new AdminRecipeIngredientGroupServiceModel(
            group.Id, group.Name, [.. group.Lines.Select(line => new AdminRecipeIngredientLineServiceModel(line.Id, line.Text, ParseModel(line.Parse)))]))],
        [.. Numbered(recipe.StepGroups).Select(numbered => new AdminRecipeStepGroupServiceModel(
            numbered.Group.Id, numbered.Group.Name, numbered.Steps))],
        recipe.CreatedAt,
        recipe.UpdatedAt,
        recipe.PublishedAt,
        warnings ?? [],
        AdminTags(recipe));

    /// <summary>
    /// One of an account's own submissions as its list shows it (RP.3.5). The slug is answered only for a recipe
    /// that is public: a draft's slug is the server's own and is of no use to its author (PC-306).
    /// </summary>
    public static SubmissionSummaryServiceModel ToSubmissionSummary(RecipeSummaryRecord recipe) => new(
        recipe.Id,
        recipe.Title,
        recipe.Status,
        Editable(recipe.Status),
        recipe.HasHeroPicture,
        recipe.UpdatedAt,
        recipe.Status == RecipeStatuses.Published ? recipe.Slug : null);

    /// <summary>
    /// One of an account's own submissions, as the guided form reads it (RP.3.5, CM-01): the content with the parse
    /// beside every line, and the tags a visitor would be shown. No author id, because the one account that may read
    /// this is the author; no test-kitchen mark, because only editorial recipes are tested; no moderator's tag
    /// override and no retired slug.
    /// </summary>
    public static SubmissionServiceModel ToSubmissionModel(
        RecipeRecord recipe, IReadOnlyList<RecipeWarningServiceModel>? warnings = null) => new(
        recipe.Id,
        recipe.Title,
        recipe.Summary,
        recipe.Status,
        recipe.Version,
        Editable(recipe.Status),
        Times(recipe.Facts),
        Yield(recipe.Facts),
        recipe.Facts.Difficulty,
        AdminTaxonomy(recipe.Terms),
        ToPicture(recipe.HeroPicture),
        [.. recipe.Gallery.Select(picture => ToPicture(picture)!)],
        [.. recipe.IngredientGroups.Select(group => new AdminRecipeIngredientGroupServiceModel(
            group.Id, group.Name, [.. group.Lines.Select(line => new AdminRecipeIngredientLineServiceModel(line.Id, line.Text, ParseModel(line.Parse)))]))],
        [.. Numbered(recipe.StepGroups).Select(numbered => new AdminRecipeStepGroupServiceModel(
            numbered.Group.Id, numbered.Group.Name, numbered.Steps))],
        PublicTags(recipe),
        recipe.Status == RecipeStatuses.Published ? recipe.Slug : null,
        recipe.CreatedAt,
        recipe.UpdatedAt,
        recipe.PublishedAt,
        warnings ?? []);

    /// <summary>
    /// Whether a submission's author may still change it: a draft and nothing else (RP.3.5). The server's answer, so
    /// no page reasons about states — a submitted recipe is with the moderators, a published one is edited as a new
    /// version for review (RC-11, RP.10.13), and a hidden one is what a moderator refused.
    /// </summary>
    private static bool Editable(string status) => status == RecipeStatuses.Draft;

    /// <summary>
    /// What the parser made of one line it has only been shown, never saved (RP.3.5's preview). Its own shape, with
    /// no <c>parsedAt</c>: nothing was written, so there is no instant to name.
    /// </summary>
    public static IngredientLinePreviewParseServiceModel ToPreviewParse(
        LineParse parse, IReadOnlyDictionary<Guid, IngredientRef> ingredients)
    {
        ArgumentNullException.ThrowIfNull(parse);

        var ingredient = parse.IngredientId is { } id && ingredients.TryGetValue(id, out var found) ? found : null;
        var record = new LineParseRecord(parse, ingredient, ParsedAt: null);

        return new IngredientLinePreviewParseServiceModel(
            parse.Status,
            parse.Confidence,
            parse.Reasons,
            parse.ParserVersion,

            // The structure whatever the reading, as the editors' screens carry it and unlike a visitor's read
            // (PC-145). A visitor must not be shown a structure nobody trusts; the author of the line is the person
            // who can fix it, and showing them what was read of "1 1/2 Tbsp lemon juice" while saying it needs a
            // second look is the whole point of a preview.
            Structure(record));
    }

    /// <summary>
    /// Every tag as editors and moderators see it (RP.1.9): the computed state with the lines behind it, the override
    /// if any, and what is in effect.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The allergens are settled first, because two diets read them. An override is in effect unless it is
    /// <b>lapsed</b>, which only a permissive one — free of, suitable — can be (PC-151): when the recipe's lines or what
    /// Catalog says about their ingredients have changed since it was set; when the ingredients now show the tag is
    /// <c>contains</c> or <c>not-suitable</c>; or, for a diet, when an allergen in effect contradicts it (vegan and milk).
    /// </para>
    /// <para>
    /// Dairy-free is never overridden: it is the milk allergen's state in effect, computed or overridden, so the two
    /// can never disagree (PC-153).
    /// </para>
    /// </remarks>
    public static AdminRecipeTagsServiceModel AdminTags(RecipeRecord recipe)
    {
        var lines = recipe.Lines;
        var facts = recipe.IngredientFacts ?? new Dictionary<Guid, IngredientFactsRecord>();
        var fingerprint = RecipeTagRules.Fingerprint(lines, facts);
        var overrides = (recipe.TagOverrides ?? []).ToDictionary(tag => tag.Tag, StringComparer.Ordinal);
        var computed = RecipeTagRules.Compute(lines, facts).ToDictionary(tag => tag.Tag.Key, StringComparer.Ordinal);

        AdminRecipeTagServiceModel Of(ComputedTag tag, Func<string, bool>? contradicted = null)
        {
            AdminTagOverrideServiceModel? shown = null;
            var (state, basis) = (tag.State, RecipeTagBases.Computed);

            if (overrides.TryGetValue(tag.Tag.Key, out var given))
            {
                var lapsed = RecipeTagStates.IsPermissive(given.State)
                    && (given.LinesFingerprint != fingerprint
                        || RecipeTagStates.IsKnownAgainst(tag.State)
                        || contradicted?.Invoke(given.State) == true);

                shown = new AdminTagOverrideServiceModel(given.State, given.Reason, given.ModeratorAccountId, given.SetAt, lapsed);
                if (!lapsed)
                {
                    (state, basis) = (given.State, RecipeTagBases.Override);
                }
            }

            return new AdminRecipeTagServiceModel(
                tag.Tag.Key, tag.Tag.Name, state, basis, tag.State, tag.LineIds, tag.Tag.NeedsNutrition, shown);
        }

        var allergens = RecipeTagRules.Allergens.Select(tag => Of(computed[tag.Key])).ToList();
        var inEffect = allergens.ToDictionary(tag => tag.Key, tag => tag.State, StringComparer.Ordinal);

        var diets = new List<AdminRecipeTagServiceModel>();
        foreach (var tag in RecipeTagRules.Diets)
        {
            var diet = computed[tag.Key];
            if (tag.Key == RecipeTagRules.DairyFree)
            {
                // Milk's state in effect, whatever made it so.
                var milk = allergens.Single(allergen => allergen.Key == "milk");
                diets.Add(new AdminRecipeTagServiceModel(
                    tag.Key,
                    tag.Name,
                    RecipeTagRules.DairyFreeFor(milk.State),
                    milk.Basis,
                    diet.State,
                    diet.LineIds,
                    NeedsNutrition: false,
                    Override: null));
                continue;
            }

            diets.Add(Of(diet, state => RecipeTagRules.Contradicts(tag.Key, state, inEffect)));
        }

        return new AdminRecipeTagsServiceModel(diets, allergens);
    }

    /// <summary>The tags a visitor sees: each one's state in effect and where it came from, nothing about who or why.</summary>
    private static RecipeTagsServiceModel PublicTags(RecipeRecord recipe)
    {
        var tags = AdminTags(recipe);
        static RecipeTagServiceModel Of(AdminRecipeTagServiceModel tag) => new(tag.Key, tag.Name, tag.State, tag.Basis);
        return new RecipeTagsServiceModel([.. tags.Diets.Select(Of)], [.. tags.Allergens.Select(Of)]);
    }

    /// <summary>
    /// One tag action as the recipe's audit route answers it, read out of the admin audit log (RP.3.1). The route's
    /// shape is unchanged from RP.1.9's: <c>action</c> is still <c>set</c> or <c>cleared</c>, and the log's own
    /// <c>recipes.tag.override-set</c> is this route's word for it.
    /// </summary>
    public static RecipeTagAuditServiceModel ToAudit(AdminAuditEntryServiceModel entry) => new(
        entry.Id,
        entry.SubjectKey ?? string.Empty,
        entry.Action == AdminAuditActions.RecipeTagOverrideSet ? RecipeTagAuditActions.Set : RecipeTagAuditActions.Cleared,
        entry.FromState ?? string.Empty,
        entry.ToState,
        entry.Reason ?? string.Empty,
        entry.ActorAccountId,
        entry.At);

    /// <summary>
    /// The heading a page draws for one group, with the rule applied once, here, on the server (RC-03,
    /// <c>.claude/rules/recipes.md</c>: "a recipe with one group shows no heading").
    /// </summary>
    /// <remarks>
    /// A heading separates one group from another, so a recipe with a single group has nothing to separate from and
    /// draws none — even when that group has a name. The name is not lost: it is still stored, the editors' answer
    /// still carries it, and it comes back the moment a second group makes a heading worth drawing. Deciding it
    /// here means the page, the SSR render and the apps cannot disagree about it.
    /// </remarks>
    private static string? Heading(string? name, int groupCount) => groupCount > 1 ? name : null;

    /// <summary>
    /// The recipe's times with the total worked out, or null when its author entered none — so a page that is given
    /// times always has a total to show (PC-122).
    /// </summary>
    private static RecipeTimesServiceModel? Times(RecipeFacts facts) =>
        RecipeFactRules.TotalMinutes(facts.PrepMinutes, facts.CookMinutes, facts.RestMinutes) is { } total
            ? new RecipeTimesServiceModel(facts.PrepMinutes, facts.CookMinutes, facts.RestMinutes, total)
            : null;

    /// <summary>What the recipe makes, or null when its author gave neither its wording nor a serving count.</summary>
    private static RecipeYieldServiceModel? Yield(RecipeFacts facts) =>
        facts.YieldText is null && facts.Servings is null && facts.Batch is null
            ? null
            : new RecipeYieldServiceModel(
                facts.YieldText,
                facts.Servings,
                facts.Batch is { } batch ? new RecipeYieldBatchServiceModel(ToQuantity(batch.Quantity), batch.UnitKey, batch.UnitText) : null);

    /// <summary>One line waiting for a person, as the review queue answers it.</summary>
    public static AdminLineReviewServiceModel ToReviewModel(LineReviewRecord line) => new(
        line.RecipeId, line.RecipeSlug, line.RecipeTitle, line.RecipeVersion, line.LineId, line.Text, ParseModel(line.Parse));

    /// <summary>
    /// A line's parse as its editors see it, in any state. A line no save has parsed yet is <c>unparsed</c>, with
    /// nothing in structure.
    /// </summary>
    public static RecipeLineParseServiceModel ParseModel(LineParseRecord? parse) => parse is null
        ? new RecipeLineParseServiceModel(ParseStatuses.Unparsed, null, [], null, null, null)
        : new RecipeLineParseServiceModel(
            parse.Parse.Status,
            parse.Parse.Confidence,
            parse.Parse.Reasons,
            parse.Parse.ParserVersion,
            parse.ParsedAt,
            Structure(parse));

    /// <summary>
    /// The line in structure for a visitor: only when its parse may be used without a person (PC-145). A line still
    /// waiting for one is its text alone, which is all a page needs to show it.
    /// </summary>
    private static RecipeLineStructureServiceModel? PublicStructure(LineParseRecord? parse) =>
        parse is not null && ParseStatuses.IsTrusted(parse.Parse.Status) ? Structure(parse) : null;

    private static RecipeLineStructureServiceModel Structure(LineParseRecord parse) => new(
        parse.Parse.Quantity is { } quantity ? ToQuantity(quantity) : null,
        parse.Parse.UnitKey,
        parse.Parse.UnitText,
        parse.Ingredient is { } ingredient ? new RecipeIngredientRefServiceModel(ingredient.Key, ingredient.Name) : null,
        parse.Parse.Item,
        parse.Parse.Preparation,
        parse.Parse.Optional);

    /// <summary>An amount as the server answers it, with the words a cook reads written here (PC-142).</summary>
    public static RecipeQuantityServiceModel ToQuantity(LineQuantity quantity)
    {
        RecipeRationalServiceModel? Of(Rational? value) =>
            value is { } rational ? new RecipeRationalServiceModel(rational.Numerator, rational.Denominator) : null;

        return quantity.Kind == QuantityKinds.Amount
            ? new RecipeQuantityServiceModel(quantity.Kind, Of(quantity.Low), null, null, quantity.ToDisplay())
            : new RecipeQuantityServiceModel(quantity.Kind, null, Of(quantity.Low), Of(quantity.High), quantity.ToDisplay());
    }

    /// <summary>
    /// What the test kitchen says about the recipe, as Editorial last told Recipes (ED-01, RP.4.2). The notes are
    /// drawn only where the mark is: a withdrawal clears both, and a note without a mark would be a verdict nobody
    /// stands behind.
    /// </summary>
    private static RecipeTestKitchenServiceModel TestKitchen(DateTimeOffset? testedAt, string? notes) =>
        new(testedAt is not null, testedAt, testedAt is null ? null : notes);

    /// <summary>
    /// The recipe's offered terms by facet, in its editor's order. A retired term is left out: a page does not show a
    /// term a visitor can no longer browse by, and the recipe keeps it for its editors (PC-132).
    /// </summary>
    private static RecipeTaxonomyServiceModel PublicTaxonomy(IReadOnlyList<RecipeTermRecord> terms)
    {
        IReadOnlyList<RecipeTermServiceModel> Of(string facet) =>
        [
            .. terms
                .Where(term => term.Facet == facet && term.State == TaxonomyTermStates.Active)
                .OrderBy(term => term.Position)
                .Select(term => new RecipeTermServiceModel(term.Key, term.Name)),
        ];

        return new RecipeTaxonomyServiceModel(
            Of(TaxonomyFacets.Cuisine),
            Of(TaxonomyFacets.Course),
            Of(TaxonomyFacets.MealType),
            Of(TaxonomyFacets.Occasion),
            Of(TaxonomyFacets.Season),
            Of(TaxonomyFacets.MainIngredient),
            Of(TaxonomyFacets.Technique),
            Of(TaxonomyFacets.Equipment));
    }

    /// <summary>Every one of the recipe's terms by facet, in its editor's order, with whether it is still offered.</summary>
    private static AdminRecipeTaxonomyServiceModel AdminTaxonomy(IReadOnlyList<RecipeTermRecord> terms)
    {
        IReadOnlyList<AdminRecipeTermServiceModel> Of(string facet) =>
        [
            .. terms
                .Where(term => term.Facet == facet)
                .OrderBy(term => term.Position)
                .Select(term => new AdminRecipeTermServiceModel(
                    term.Key, term.Name, Retired: term.State != TaxonomyTermStates.Active)),
        ];

        return new AdminRecipeTaxonomyServiceModel(
            Of(TaxonomyFacets.Cuisine),
            Of(TaxonomyFacets.Course),
            Of(TaxonomyFacets.MealType),
            Of(TaxonomyFacets.Occasion),
            Of(TaxonomyFacets.Season),
            Of(TaxonomyFacets.MainIngredient),
            Of(TaxonomyFacets.Technique),
            Of(TaxonomyFacets.Equipment));
    }

    private static IReadOnlyList<RecipeIngredientLineServiceModel> Lines(
        IReadOnlyList<RecipeIngredientLineRecord> lines,
        Exact factor,
        string? system,
        IReadOnlyDictionary<Guid, IngredientFactsRecord>? facts) =>
    [
        .. lines.Select(line => new RecipeIngredientLineServiceModel(
            line.Id,
            line.Text,
            PublicStructure(line.Parse),
            RecipeScaler.Line(
                line.Text,
                line.Parse?.Parse,
                factor,
                system,
                line.Parse?.Parse.IngredientId is { } ingredient && facts?.GetValueOrDefault(ingredient) is { } known ? known.Measures : null))),
    ];

    /// <summary>
    /// Every step group's steps with the number a cook reads: 1 to n across the whole method, running on through
    /// each heading rather than restarting at it (PC-117).
    /// </summary>
    /// <remarks>
    /// Counted here, on the server, for the reason the heading is: the browser does no domain arithmetic
    /// (<c>.claude/rules/frontend.md</c>), and a number computed in three clients is three chances for a cook
    /// following step 7 on a phone and step 7 read aloud by an app to be looking at different steps. It is not
    /// stored, because it is not a fact about the step — it is a fact about where the step sits, and a reorder or a
    /// group's deletion changes it without touching the step at all.
    /// </remarks>
    private static IEnumerable<(RecipeStepGroupRecord Group, IReadOnlyList<RecipeStepServiceModel> Steps)> Numbered(
        IReadOnlyList<RecipeStepGroupRecord> groups)
    {
        var number = 0;

        foreach (var group in groups)
        {
            var steps = new List<RecipeStepServiceModel>(group.Steps.Count);

            foreach (var step in group.Steps)
            {
                steps.Add(new RecipeStepServiceModel(
                    step.Id,
                    ++number,
                    step.Text,
                    ToPicture(step.Picture),
                    step.TimerSeconds,
                    step.IngredientLineIds));
            }

            yield return (group, steps);
        }
    }

    /// <summary>One projected picture as a page draws it. Shared with the recipe box (RP.1.19).</summary>
    internal static RecipePictureServiceModel? ToPicture(PictureRecord? picture) => picture is null
        ? null
        : new RecipePictureServiceModel(
            picture.AssetId,
            picture.Width,
            picture.Height,
            picture.AltText,
            picture.RightsHolder,
            picture.Attribution,
            Sources(picture.Renditions));

    /// <summary>
    /// One source per format, in <see cref="FormatOrder"/>. A format with no renditions is left out rather than
    /// offered empty, and a format Media adds later that this list does not rank goes last, in its own source,
    /// rather than being dropped.
    /// </summary>
    private static IReadOnlyList<RecipeSourceServiceModel> Sources(IReadOnlyList<RenditionRecord> renditions)
    {
        var sources = new List<RecipeSourceServiceModel>();

        var formats = renditions
            .Select(rendition => rendition.Format)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(format => Array.IndexOf(FormatOrder, format) is var rank && rank >= 0 ? rank : FormatOrder.Length)
            .ThenBy(format => format, StringComparer.Ordinal);

        foreach (var format in formats)
        {
            var ofFormat = renditions
                .Where(rendition => rendition.Format == format)
                .OrderBy(rendition => rendition.Width)
                .Select(rendition => new RecipeRenditionServiceModel(
                    rendition.Id, MediaRoutes.RenditionUrl(rendition.Id), rendition.Width, rendition.Height, rendition.ByteSize))
                .ToList();

            // Each URL with its width descriptor, narrowest first: the attribute value a page writes verbatim.
            var srcset = string.Join(
                ", ",
                ofFormat.Select(rendition => $"{rendition.Url} {rendition.Width.ToString(CultureInfo.InvariantCulture)}w"));

            sources.Add(new RecipeSourceServiceModel(format, MediaTypeOf(renditions, format), srcset, ofFormat));
        }

        return sources;
    }

    /// <summary>The media type Media published for that format, which is what the <c>&lt;source&gt;</c> declares.</summary>
    private static string MediaTypeOf(IReadOnlyList<RenditionRecord> renditions, string format) =>
        renditions.First(rendition => rendition.Format == format).MediaType;
}
