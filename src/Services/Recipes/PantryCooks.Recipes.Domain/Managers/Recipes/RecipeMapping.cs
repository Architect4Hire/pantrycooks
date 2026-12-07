using System.Globalization;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Pictures;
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

    public static RecipeServiceModel ToPublicModel(RecipeRecord recipe, string? redirectedFromSlug) => new(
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
        TestKitchen(recipe.TestedAt),
        ToPicture(recipe.HeroPicture),
        [.. recipe.Gallery.Select(picture => ToPicture(picture)!)],
        [.. recipe.IngredientGroups.Select((group, index) => new RecipeIngredientGroupServiceModel(
            group.Id, Heading(group.Name, recipe.IngredientGroups.Count), Lines(group.Lines)))],
        [.. Numbered(recipe.StepGroups).Select(numbered => new RecipeStepGroupServiceModel(
            numbered.Group.Id, Heading(numbered.Group.Name, recipe.StepGroups.Count), numbered.Steps))],
        recipe.PublishedAt,
        recipe.UpdatedAt);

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
        TestKitchen(recipe.TestedAt),
        ToPicture(recipe.HeroPicture),
        [.. recipe.Gallery.Select(picture => ToPicture(picture)!)],
        [.. recipe.IngredientGroups.Select(group => new AdminRecipeIngredientGroupServiceModel(
            group.Id, group.Name, [.. group.Lines.Select(line => new AdminRecipeIngredientLineServiceModel(line.Id, line.Text, ParseModel(line.Parse)))]))],
        [.. Numbered(recipe.StepGroups).Select(numbered => new AdminRecipeStepGroupServiceModel(
            numbered.Group.Id, numbered.Group.Name, numbered.Steps))],
        recipe.CreatedAt,
        recipe.UpdatedAt,
        recipe.PublishedAt,
        warnings ?? []);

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

    private static RecipeTestKitchenServiceModel TestKitchen(DateTimeOffset? testedAt) => new(testedAt is not null, testedAt);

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
        IReadOnlyList<RecipeIngredientLineRecord> lines) =>
        [.. lines.Select(line => new RecipeIngredientLineServiceModel(line.Id, line.Text, PublicStructure(line.Parse)))];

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

    private static RecipePictureServiceModel? ToPicture(PictureRecord? picture) => picture is null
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
