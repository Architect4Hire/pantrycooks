using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// What a recipe may be: the rules every write of a recipe's content is held to, whoever is writing it. An editor's
/// create and save (RP.1.2), a member's submission (RP.3.5, CM-01) and the prompts that bring syndication and import
/// all write the same recipe, so the title, the summary, the groups, the lines and their parses, the steps and their
/// references, the times, the yield, the difficulty, the taxonomy terms and the pictures are checked in one place
/// and not once per route.
/// </summary>
/// <remarks>
/// Business to Business inside one module, which <c>.claude/rules/backend.md</c> allows for a rule one Business
/// owns: <c>RecipeAdminBusiness</c> and <c>RecipeSubmissionBusiness</c> both call this rather than copy it. Two
/// copies of the content rules would be two answers to "what may a recipe be", and the second would be the one a
/// cook's submission was judged by (PC-304).
/// </remarks>
internal interface IRecipeContentBusiness
{
    /// <summary>
    /// The content as it will be written and what writing it costs, or the problem to answer with.
    /// </summary>
    /// <param name="title">The title, as its author wrote it. Required.</param>
    /// <param name="slug">The slug to write, or null to leave the recipe's alone.</param>
    /// <param name="summary">The summary, or null.</param>
    /// <param name="heroPictureAssetId">A Media asset id, or null.</param>
    /// <param name="galleryAssetIds">Media asset ids in order, or null.</param>
    /// <param name="ingredientGroups">The ingredient groups, or null to leave the recipe's grouping alone.</param>
    /// <param name="stepGroups">The step groups, by the same rule.</param>
    /// <param name="times">Its times, or null.</param>
    /// <param name="yield">Its yield, or null.</param>
    /// <param name="difficulty">Its difficulty, or null.</param>
    /// <param name="taxonomy">Its taxonomy terms by facet, or null.</param>
    /// <param name="existing">The recipe as it stands, or null on a create.</param>
    /// <param name="cancellationToken">The request's cancellation.</param>
    Task<OperationResult<CheckedContent>> CheckAsync(
        string? title,
        string? slug,
        string? summary,
        Guid? heroPictureAssetId,
        IReadOnlyList<Guid>? galleryAssetIds,
        IReadOnlyList<RecipeIngredientGroupViewModel?>? ingredientGroups,
        IReadOnlyList<RecipeStepGroupViewModel?>? stepGroups,
        RecipeTimesViewModel? times,
        RecipeYieldViewModel? yield,
        string? difficulty,
        RecipeTaxonomyViewModel? taxonomy,
        RecipeRecord? existing,
        CancellationToken cancellationToken);
}

/// <summary>
/// A recipe as it will be written, and what writing it costs the caller anyway — today, the step references it
/// drops because the lines they named are going (PC-118).
/// </summary>
internal sealed record CheckedContent(RecipeContent Content, IReadOnlyList<RecipeWarningServiceModel> Warnings);

internal sealed class RecipeContentBusiness(IRecipeDataLayer recipes) : IRecipeContentBusiness
{
    /// <summary>
    /// The recipe as it will be written and what writing it costs, or the problem its writer is shown. Every picture
    /// — the hero, the gallery and every step's — is checked against the projection of Media's ready pictures: a
    /// recipe can only name a photograph the pipeline has finished, which is what makes the pipeline the only way
    /// one reaches a recipe (<c>.claude/rules/media.md</c>).
    /// </summary>
    public async Task<OperationResult<CheckedContent>> CheckAsync(
        string? title,
        string? slug,
        string? summary,
        Guid? heroPictureAssetId,
        IReadOnlyList<Guid>? galleryAssetIds,
        IReadOnlyList<RecipeIngredientGroupViewModel?>? ingredientGroups,
        IReadOnlyList<RecipeStepGroupViewModel?>? stepGroups,
        RecipeTimesViewModel? times,
        RecipeYieldViewModel? yield,
        string? difficulty,
        RecipeTaxonomyViewModel? taxonomy,
        RecipeRecord? existing,
        CancellationToken cancellationToken)
    {
        var trimmedTitle = RecipeProblems.Trimmed(title);

        if (trimmedTitle is null)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid, "A recipe needs a title.", "title", "Give the recipe a title.");
        }

        if (trimmedTitle.Length > RecipeLengths.Title)
        {
            return RecipeProblems.TooLong("title", RecipeLengths.Title);
        }

        var trimmedSummary = RecipeProblems.Trimmed(summary);
        if (trimmedSummary is { } text && text.Length > RecipeLengths.Summary)
        {
            return RecipeProblems.TooLong("summary", RecipeLengths.Summary);
        }

        // The times, yield and difficulty and both kinds of group are checked together and every problem with them
        // is answered at once, so an editor who mis-typed a cook time and two headings fixes all three in one go
        // rather than one per request. The ingredients are checked before the steps because the steps' references
        // are held to the lines that survive them (PC-118).
        var errors = new List<(string Field, string Message)>();
        var warnings = new List<RecipeWarningServiceModel>();

        var facts = RecipeFactRules.Check(times, yield, difficulty, errors);

        var checkedIngredientGroups = RecipeGroupRules.CheckIngredientGroups(
            ingredientGroups, existing?.IngredientGroups ?? [], errors);

        var recipeLineIds = (existing?.IngredientGroups ?? [])
            .SelectMany(group => group.Lines)
            .Select(line => line.Id)
            .ToHashSet();

        var checkedStepGroups = RecipeGroupRules.CheckStepGroups(
            stepGroups,
            existing?.StepGroups ?? [],
            recipeLineIds,
            RecipeGroupRules.KeptLineIds(checkedIngredientGroups, recipeLineIds),
            errors,
            warnings);

        // The terms are checked with everything above and answered with it: their shape here, then whether each key
        // is on Catalog's list, which only the projection can say (RC-06, PC-129). A retired term the recipe already
        // has may stay; one it does not have may not be added (PC-131).
        var requestedTerms = RecipeTaxonomyRules.Check(taxonomy, errors);

        var knownTerms = await recipes.FindTermsAsync(
            [.. requestedTerms.Select(term => (term.Facet, term.Key))], cancellationToken).ConfigureAwait(false);

        var terms = RecipeTaxonomyRules.Resolve(
            requestedTerms,
            knownTerms,
            (existing?.Terms ?? []).Select(term => term.TermId).ToHashSet(),
            errors);

        if (errors.Count > 0)
        {
            return RecipeProblems.Invalid(errors);
        }

        // Every line the save writes is parsed now, against the projection of Catalog's ingredients, except one a
        // person has confirmed whose text this save leaves alone (RC-02, PC-145). Deterministic, and in one lookup.
        checkedIngredientGroups = checkedIngredientGroups is null
            ? null
            : await ParseLinesAsync(checkedIngredientGroups, existing, cancellationToken).ConfigureAwait(false);

        var gallery = galleryAssetIds ?? [];

        if (gallery.Distinct().Count() != gallery.Count)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "A picture appears in the gallery twice.",
                "galleryAssetIds",
                "Name each picture once.");
        }

        // Every picture this write names, each with the field it arrived in, so a refusal points at the step rather
        // than at the recipe.
        List<(Guid AssetId, string Field)> named = [.. gallery.Select(assetId => (assetId, "galleryAssetIds"))];

        if (heroPictureAssetId is { } hero)
        {
            named.Add((hero, "heroPictureAssetId"));
        }

        if (checkedStepGroups is not null)
        {
            named.AddRange(checkedStepGroups
                .SelectMany((group, groupIndex) => group.Steps.Select((step, stepIndex) => (step, groupIndex, stepIndex)))
                .Where(each => each.step.PictureAssetId is not null)
                .Select(each => (
                    each.step.PictureAssetId!.Value,
                    $"stepGroups[{each.groupIndex}].steps[{each.stepIndex}].pictureAssetId")));
        }

        if (named.Count > 0)
        {
            var purposes = await recipes.PurposesOfAsync(
                [.. named.Select(picture => picture.AssetId).Distinct()], cancellationToken).ConfigureAwait(false);

            foreach (var (assetId, field) in named)
            {
                if (!purposes.TryGetValue(assetId, out var purpose))
                {
                    // Media has told Recipes nothing about it: still rendering, refused, or never there. Recipes
                    // cannot tell those apart, so it says the one thing it knows and advises waiting.
                    return OperationError.ForField(
                        RecipeErrorCodes.PictureNotReady,
                        "One of the pictures is not one PantryCooks has finished.",
                        field,
                        "Upload it through the photo pipeline and wait until it is ready.");
                }

                if (purpose != MediaPurposes.RecipePhoto)
                {
                    // Ready, and uploaded for something else. Waiting will not change it.
                    return OperationError.ForField(
                        RecipeErrorCodes.PictureNotARecipePhoto,
                        "One of the pictures was not uploaded as a recipe photograph.",
                        field,
                        "Upload it as a recipe photograph.");
                }
            }
        }

        return new CheckedContent(
            new RecipeContent(
                trimmedTitle,
                slug,
                trimmedSummary,
                heroPictureAssetId,
                gallery,
                checkedIngredientGroups,
                checkedStepGroups,
                facts,
                terms),
            warnings);
    }

    /// <summary>
    /// The lines with their parses (RP.1.8): each read by the grammar, every form any of them may match looked up in
    /// one query, and each completed and scored. A confirmed line whose text is unchanged carries no parse, which
    /// leaves the person's on the row.
    /// </summary>
    private async Task<IReadOnlyList<RecipeIngredientGroupDraft>> ParseLinesAsync(
        IReadOnlyList<RecipeIngredientGroupDraft> groups, RecipeRecord? existing, CancellationToken cancellationToken)
    {
        var confirmed = (existing?.IngredientGroups ?? [])
            .SelectMany(group => group.Lines)
            .Where(line => line.Parse?.Parse.Status == ParseStatuses.Confirmed)
            .ToDictionary(line => line.Id, line => line.Text);

        var readings = new Dictionary<RecipeIngredientLineDraft, LineReading>(ReferenceEqualityComparer.Instance);

        foreach (var line in groups.SelectMany(group => group.Lines))
        {
            var kept = line.Id is { } id && confirmed.TryGetValue(id, out var text) && string.Equals(text, line.Text, StringComparison.Ordinal);
            if (!kept)
            {
                readings[line] = IngredientLineGrammar.Read(line.Text);
            }
        }

        var hits = await recipes.FindIngredientWordsAsync(
            IngredientLineParser.FormsOf(readings.Values), cancellationToken).ConfigureAwait(false);

        return
        [
            .. groups.Select(group => group with
            {
                Lines =
                [
                    .. group.Lines.Select(line => readings.TryGetValue(line, out var reading)
                        ? line with { Parse = IngredientLineParser.Complete(reading, hits) }
                        : line),
                ],
            }),
        ];
    }
}
