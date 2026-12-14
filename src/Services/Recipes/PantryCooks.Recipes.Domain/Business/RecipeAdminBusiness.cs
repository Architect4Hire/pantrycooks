using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// The editors' changes to a recipe: creating one, saving it, renaming it and publishing it. Every rule about what
/// a recipe may be lives here (RC-01).
/// </summary>
internal interface IRecipeAdminBusiness
{
    Task<OperationResult<AdminRecipePageServiceModel>> ListAsync(
        string? query, string? status, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AdminRecipeServiceModel>> GetAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>A new draft, written by <paramref name="origin"/>'s author and from its source (PC-134, PC-135).</summary>
    Task<OperationResult<AdminRecipeServiceModel>> CreateAsync(
        CreateRecipeViewModel input, RecipeOrigin origin, CancellationToken cancellationToken);

    /// <summary>The test kitchen marks a recipe tested, or takes the mark off (RC-10, PC-138).</summary>
    Task<OperationResult<AdminRecipeServiceModel>> MarkTestedAsync(
        Guid recipeId, TestKitchenViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminRecipeServiceModel>> SaveAsync(
        Guid recipeId, SaveRecipeViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminRecipeServiceModel>> PublishAsync(
        Guid recipeId, int version, CancellationToken cancellationToken);

    /// <summary>A person's reading of one ingredient line, replacing the parser's until the line's text changes (PC-145).</summary>
    Task<OperationResult<AdminRecipeServiceModel>> ConfirmLineAsync(
        Guid recipeId, Guid lineId, ConfirmIngredientLineViewModel input, CancellationToken cancellationToken);

    /// <summary>The lines waiting for a person, oldest first, a page at a time (PC-145).</summary>
    Task<OperationResult<AdminLineReviewPageServiceModel>> ReviewQueueAsync(
        string? cursor, int? limit, CancellationToken cancellationToken);
}

internal sealed class RecipeAdminBusiness(IRecipeDataLayer recipes, IClock now) : IRecipeAdminBusiness
{
    /// <summary>The two words the audit log reads the test kitchen's mark by.</summary>
    private const string Tested = "tested";

    private const string NotTested = "not-tested";

    /// <summary>How many recipes a page of the editors' list holds by default, and at most.</summary>
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;

    public async Task<OperationResult<AdminRecipePageServiceModel>> ListAsync(
        string? query, string? status, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        if (status is not null && !RecipeStatuses.All.Contains(status, StringComparer.Ordinal))
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "That is not a recipe state.",
                "status",
                $"Choose one of: {string.Join(", ", RecipeStatuses.All)}.");
        }

        if (limit is < 1 or > MaxPageSize)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {MaxPageSize}.");
        }

        var take = limit ?? DefaultPageSize;

        // One more than asked for: whether there is another page is a fact about the data, not a count query.
        var found = await recipes.ListForEditorAsync(
            status, Trimmed(query), Trimmed(cursor), take + 1, cancellationToken).ConfigureAwait(false);

        var page = found.Take(take).Select(RecipeMapping.ToSummaryModel).ToList();

        return found.Count > take
            ? new AdminRecipePageServiceModel(page, page[^1].Slug)
            : new AdminRecipePageServiceModel(page, null);
    }

    public Task<OperationResult<AdminRecipeServiceModel>> GetAsync(
        Guid recipeId, CancellationToken cancellationToken) =>
        ReadAsync(recipeId, warnings: [], cancellationToken);

    /// <summary>
    /// The recipe as its editors see it, with what the write that has just finished cost them. A read carries an
    /// empty list: the warnings are a fact about one write, not about the recipe (PC-118).
    /// </summary>
    private async Task<OperationResult<AdminRecipeServiceModel>> ReadAsync(
        Guid recipeId, IReadOnlyList<RecipeWarningServiceModel> warnings, CancellationToken cancellationToken) =>
        await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false) is { } recipe
            ? RecipeMapping.ToAdminModel(recipe, warnings)
            : NotFound();

    public async Task<OperationResult<AdminRecipeServiceModel>> CreateAsync(
        CreateRecipeViewModel input, RecipeOrigin origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(origin);

        var slug = input.Slug is null ? RecipeSlugs.FromTitle(input.Title) : Normalized(input.Slug);

        if (slug is null || !RecipeSlugs.IsWellFormed(slug))
        {
            return SlugNotWellFormed(input.Slug is null);
        }

        var content = await ContentAsync(
            input.Title,
            slug,
            input.Summary,
            input.HeroPictureAssetId,
            input.GalleryAssetIds,
            input.IngredientGroups,
            input.StepGroups,
            input.Times,
            input.Yield,
            input.Difficulty,
            input.Taxonomy,

            // A create identifies no group, no line and no step, because none of them exists yet.
            existing: null,
            cancellationToken).ConfigureAwait(false);

        if (!content.Succeeded)
        {
            return content.Error;
        }

        if (await recipes.IsSlugTakenAsync(slug, exceptRecipeId: null, cancellationToken).ConfigureAwait(false))
        {
            return SlugTaken(slug);
        }

        var recipeId = Guid.CreateVersion7();

        // Recorded by the write that creates it (RP.3.1, AD-09): a create the unique slug key refuses writes neither
        // the recipe nor the row.
        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.RecipeCreated, AdminAuditSubject.Of(recipeId, slug), To: RecipeStatuses.Draft);

        if (!await recipes.CreateAsync(recipeId, content.Value.Content, slug, origin, recorded, cancellationToken).ConfigureAwait(false))
        {
            // Another editor took the slug between the check and the write.
            return SlugTaken(slug);
        }

        // A create cannot drop a reference, because there is no line yet to have referenced (PC-120).
        return await GetAsync(recipeId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminRecipeServiceModel>> SaveAsync(
        Guid recipeId, SaveRecipeViewModel input, CancellationToken cancellationToken)
    {
        var existing = await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return NotFound();
        }

        // Before anything about the content: an editor whose copy is stale is told to read again, and is not sent
        // away to wait for a picture or to shorten a title they are about to lose anyway.
        if (existing.Version != input.Version)
        {
            return Stale();
        }

        // A null slug keeps the current one: a rename is always deliberate, and never a side effect of retitling.
        var slug = input.Slug is null ? null : Normalized(input.Slug);
        if (input.Slug is not null && (slug is null || !RecipeSlugs.IsWellFormed(slug)))
        {
            return SlugNotWellFormed(fromTitle: false);
        }

        var content = await ContentAsync(
            input.Title,
            string.Equals(slug, existing.Slug, StringComparison.Ordinal) ? null : slug,
            input.Summary,
            input.HeroPictureAssetId,
            input.GalleryAssetIds,
            input.IngredientGroups,
            input.StepGroups,
            input.Times,
            input.Yield,
            input.Difficulty,
            input.Taxonomy,
            existing,
            cancellationToken).ConfigureAwait(false);

        if (!content.Succeeded)
        {
            return content.Error;
        }

        // The slug it is saved under: a rename says which it became, so the log reads as the page's history does.
        var renamed = slug is not null && !string.Equals(slug, existing.Slug, StringComparison.Ordinal);
        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.RecipeSaved,
            AdminAuditSubject.Of(recipeId, slug ?? existing.Slug),
            From: renamed ? existing.Slug : null,
            To: renamed ? slug : null);

        var outcome = await recipes.SaveAsync(
            recipeId, content.Value.Content, input.Version, recorded, cancellationToken).ConfigureAwait(false);

        return outcome switch
        {
            SaveOutcome.Saved => await ReadAsync(recipeId, content.Value.Warnings, cancellationToken).ConfigureAwait(false),
            SaveOutcome.SlugTaken => SlugTaken(slug!),
            SaveOutcome.Unknown => NotFound(),

            // The row went or moved on between the read above and the write; either way nothing was written.
            _ => Stale(),
        };
    }

    public async Task<OperationResult<AdminRecipeServiceModel>> PublishAsync(
        Guid recipeId, int version, CancellationToken cancellationToken)
    {
        var existing = await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return NotFound();
        }

        // Already public: nothing to write, so nothing moves — not the version, not `updatedAt`, which a page shows.
        // Answered before the version is looked at, deliberately: a client whose first publish succeeded and whose
        // answer was lost retries with the version it still holds, and the honest reply is the published recipe
        // rather than "read it again". The version guards a change, and this change has already happened.
        if (existing.Status == RecipeStatuses.Published)
        {
            return RecipeMapping.ToAdminModel(existing);
        }

        if (existing.Version != version)
        {
            return Stale();
        }

        // Only a draft is published here. A recipe moderation has hidden, or an editor has retired, leaves that
        // state by its own command (`.claude/rules/recipes.md`, "Sources and states"), and a submitted or
        // in-review recipe becomes public on Community's `ModerationDecided` and not on an editor's say-so. None of
        // those states is reachable yet; the gate is here so that the prompt which makes one reachable does not
        // silently hand this route a way around moderation.
        if (existing.Status != RecipeStatuses.Draft)
        {
            return NotPublishable(existing.Status);
        }

        // The editors publish the editorial desk's recipes and nothing else. A community or syndicated recipe becomes
        // public through moderation, on Community's ModerationDecided (.claude/rules/community.md, PF-02, PF-03), and
        // an imported or AI-adapted one never does (RC-10, PC-136). No route creates any of them yet; the gate is here
        // so the prompt that does cannot hand this route a way around moderation or privacy.
        if (existing.Source != RecipeSources.Editorial)
        {
            return OperationError.Of(
                RecipeErrorCodes.NotPublishable,
                $"A recipe from '{existing.Source}' is not published from here. A community or syndicated recipe is "
                + "published through moderation; an imported or AI-adapted one is never published.");
        }

        // Set once: a rename, an edit or a later publication does not move the date the recipe became public, which
        // is what a page shows and what a sitemap will order by.
        var publishedAt = existing.PublishedAt ?? now.UtcNow;

        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.RecipePublished,
            AdminAuditSubject.Of(recipeId, existing.Slug),
            From: existing.Status,
            To: RecipeStatuses.Published);

        return await recipes.MarkPublishedAsync(recipeId, version, publishedAt, recorded, cancellationToken).ConfigureAwait(false)
            ? await GetAsync(recipeId, cancellationToken).ConfigureAwait(false)
            : Stale();
    }

    public async Task<OperationResult<AdminRecipeServiceModel>> MarkTestedAsync(
        Guid recipeId, TestKitchenViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Said, never assumed: a body that leaves it out must not take the mark off by defaulting to false.
        if (input.Tested is not { } tested)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "Say whether the recipe is tested.",
                "tested",
                "Send true to mark it tested, or false to take the mark off.");
        }

        var existing = await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return NotFound();
        }

        // The test kitchen tests what PantryCooks' editors wrote (ED-01). A community recipe, a syndicated one and a
        // private copy are never marked tested, and an AI-adapted one least of all: AI never passes for tested.
        if (existing.Source != RecipeSources.Testable)
        {
            return OperationError.Of(
                RecipeErrorCodes.NotTestable,
                $"A recipe from '{existing.Source}' is not one the test kitchen marks tested. Only editorial recipes are.");
        }

        // Already as asked: nothing to write, so nothing moves — not the version and not the date it was first
        // marked. Answered before the version is looked at, as a publish is, so a retry whose first answer was lost
        // gets the recipe rather than "read it again".
        if ((existing.TestedAt is not null) == tested)
        {
            return RecipeMapping.ToAdminModel(existing);
        }

        if (existing.Version != input.Version)
        {
            return Stale();
        }

        // The trail PC-139 recorded as missing: who marked a recipe tested, and who took the mark off.
        var recorded = new AdminAuditEntryDraft(
            tested ? AdminAuditActions.RecipeTestKitchenSet : AdminAuditActions.RecipeTestKitchenCleared,
            AdminAuditSubject.Of(recipeId, existing.Slug),
            From: existing.TestedAt is null ? NotTested : Tested,
            To: tested ? Tested : NotTested);

        return await recipes.MarkTestedAsync(
                recipeId, input.Version, tested ? now.UtcNow : null, recorded, cancellationToken).ConfigureAwait(false)
            ? await GetAsync(recipeId, cancellationToken).ConfigureAwait(false)
            : Stale();
    }

    /// <summary>
    /// The recipe as it will be written and what writing it costs, or the error an editor is shown. Every picture
    /// — the hero, the gallery and every step's — is checked against the projection of Media's ready pictures: a
    /// recipe can only name a photograph the pipeline has finished, which is what makes the pipeline the only way
    /// one reaches a recipe (<c>.claude/rules/media.md</c>).
    /// </summary>
    private async Task<OperationResult<CheckedContent>> ContentAsync(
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
        var trimmedTitle = Trimmed(title);

        if (trimmedTitle is null)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid, "A recipe needs a title.", "title", "Give the recipe a title.");
        }

        if (trimmedTitle.Length > RecipeLengths.Title)
        {
            return TooLong("title", RecipeLengths.Title);
        }

        var trimmedSummary = Trimmed(summary);
        if (trimmedSummary is { } text && text.Length > RecipeLengths.Summary)
        {
            return TooLong("summary", RecipeLengths.Summary);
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
            return Invalid(errors);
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

    public async Task<OperationResult<AdminRecipeServiceModel>> ConfirmLineAsync(
        Guid recipeId, Guid lineId, ConfirmIngredientLineViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var existing = await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return NotFound();
        }

        if (existing.Version != input.Version)
        {
            return Stale();
        }

        if (!existing.IngredientGroups.SelectMany(group => group.Lines).Any(line => line.Id == lineId))
        {
            return LineNotFound();
        }

        var errors = new List<(string Field, string Message)>();

        var quantity = QuantityRules.Check(input.Quantity, "quantity", allowToTaste: true, errors);
        var unit = QuantityRules.Unit(input.Unit, "unit", errors);
        var unitText = QuantityRules.Words(input.UnitText, RecipeParseLengths.UnitText, "unitText", errors);
        var item = QuantityRules.Words(input.Item, RecipeParseLengths.Item, "item", errors);
        var preparation = QuantityRules.Words(input.Preparation, RecipeParseLengths.Preparation, "preparation", errors);

        Guid? ingredientId = null;
        if (!string.IsNullOrWhiteSpace(input.Ingredient))
        {
            var key = input.Ingredient.Trim();

            // Only an ingredient the catalogue offers: a retired one is no one's answer now, and one the projection
            // has not heard of may be on its way (the backfill) or may not exist — either way, not confirmable yet.
            if (await recipes.FindIngredientByKeyAsync(key, cancellationToken).ConfigureAwait(false) is { } found
                && found.State == IngredientStates.Active)
            {
                ingredientId = found.Id;
            }
            else
            {
                errors.Add(("ingredient", $"'{(key.Length > 60 ? key[..60] : key)}' is not an ingredient the catalogue offers."));
            }
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var parse = new LineParse(
            ParseStatuses.Confirmed,
            Confidence: 100,
            Reasons: [],
            quantity,
            unit,
            unitText,
            ingredientId,
            item,
            preparation,
            input.Optional ?? false,
            ParserVersion: null);

        // The line is the subject; the recipe's slug is how a person finds it. Never the line's text, which is the
        // author's words and not a key.
        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.IngredientLineParseConfirmed,
            AdminAuditSubject.Of(lineId, existing.Slug),
            From: existing.Lines.FirstOrDefault(line => line.Id == lineId)?.Parse?.Parse.Status ?? ParseStatuses.Unparsed,
            To: ParseStatuses.Confirmed);

        return await recipes.ConfirmLineAsync(recipeId, input.Version, lineId, parse, recorded, cancellationToken).ConfigureAwait(false) switch
        {
            LineWrite.Written => await GetAsync(recipeId, cancellationToken).ConfigureAwait(false),
            LineWrite.UnknownLine => LineNotFound(),
            _ => Stale(),
        };
    }

    public async Task<OperationResult<AdminLineReviewPageServiceModel>> ReviewQueueAsync(
        string? cursor, int? limit, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > MaxPageSize)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid, "That is not a page size.", "limit", $"Ask for between 1 and {MaxPageSize}.");
        }

        (DateTimeOffset, Guid)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            if (ReviewCursor.Read(cursor) is not { } parsed)
            {
                return OperationError.ForField(
                    RecipeErrorCodes.RecipeInvalid, "That is not a cursor.", "cursor", "Send the nextCursor of the page before.");
            }

            after = parsed;
        }

        var take = limit ?? DefaultPageSize;
        var found = await recipes.ListForReviewAsync(after, take + 1, cancellationToken).ConfigureAwait(false);
        var page = found.Take(take).ToList();

        return new AdminLineReviewPageServiceModel(
            [.. page.Select(RecipeMapping.ToReviewModel)],
            found.Count > take ? ReviewCursor.Write(page[^1].Parse.ParsedAt!.Value, page[^1].LineId) : null);
    }

    /// <summary>
    /// A recipe as it will be written, and what writing it costs the caller anyway — today, the step references it
    /// drops because the lines they named are going (PC-118).
    /// </summary>
    private sealed record CheckedContent(RecipeContent Content, IReadOnlyList<RecipeWarningServiceModel> Warnings);

    private static string? Normalized(string slug) => Trimmed(slug)?.ToLowerInvariant();

    private static string? Trimmed(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Every problem with one part of a request, answered together, each under the path of the field it is about
    /// (Catalog's shape, RP.0.9).
    /// </summary>
    private static OperationError Invalid(IEnumerable<(string Field, string Message)> errors) =>
        new(RecipeErrorCodes.RecipeInvalid,
            "That is not a recipe PantryCooks can keep.",
            errors
                .GroupBy(error => error.Field, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.Message).ToArray(),
                    StringComparer.Ordinal));

    private static OperationError NotFound() =>
        OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such recipe.");

    private static OperationError LineNotFound() =>
        OperationError.Of(RecipeErrorCodes.RecipeNotFound, "That recipe has no such ingredient line.");

    private static OperationError NotPublishable(string status) =>
        OperationError.Of(
            RecipeErrorCodes.NotPublishable,
            $"A recipe that is '{status}' is not published from here. Only a draft is.");

    private static OperationError Stale() =>
        OperationError.Of(
            RecipeErrorCodes.Stale,
            "Another editor saved this recipe first. Read it again; nothing of this change was kept.");

    private static OperationError SlugTaken(string slug) =>
        OperationError.ForField(
            RecipeErrorCodes.SlugTaken,
            "That slug has already been used by a recipe.",
            "slug",
            $"'{slug}' belongs to another recipe, now or before it was renamed. Choose another.");

    private static OperationError SlugNotWellFormed(bool fromTitle) =>
        fromTitle
            ? OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "No slug could be made from that title.",
                "slug",
                "Give the recipe a slug of lower-case words separated by hyphens.")
            : OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "That is not a slug.",
                "slug",
                "Use lower-case letters, digits and single hyphens, beginning and ending with a letter or digit.");

    private static OperationError TooLong(string field, int limit) =>
        OperationError.ForField(
            RecipeErrorCodes.RecipeInvalid,
            $"The {field} is longer than PantryCooks keeps.",
            field,
            $"Use at most {limit} characters.");
}

/// <summary>
/// The review queue's cursor: the last line's parse time and id, opaque to the caller. Ticks rather than a formatted
/// time, so it reads back to exactly the instant it was written from.
/// </summary>
internal static class ReviewCursor
{
    public static string Write(DateTimeOffset parsedAt, Guid lineId) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{parsedAt.UtcTicks}.{lineId:N}");

    public static (DateTimeOffset ParsedAt, Guid LineId)? Read(string cursor)
    {
        var parts = cursor.Split('.');

        return parts.Length == 2
            && long.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var lineId)
                ? (new DateTimeOffset(ticks, TimeSpan.Zero), lineId)
                : null;
    }
}
