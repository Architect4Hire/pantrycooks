using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// What a member may do with a recipe of their own (CM-01, RP.3.5): write it, change it while it is a draft, and
/// send it for moderation. Everything about what a recipe may <em>be</em> is
/// <see cref="IRecipeContentBusiness"/>'s, which an editor's save uses too (PC-304); what is here is whose recipe it
/// is, which states its author may still change it in, and what sending it costs their allowance.
/// </summary>
/// <remarks>
/// Nothing here publishes anything. A submission becomes public on Community's <c>ModerationDecided</c> and nowhere
/// else (<c>.claude/rules/recipes.md</c>, "Sources and states"), which is why this Business has no path that writes
/// <c>published</c>.
/// </remarks>
internal interface IRecipeSubmissionBusiness
{
    /// <summary>One page of the account's own submissions, newest change first, with what it has left to send.</summary>
    Task<OperationResult<SubmissionPageServiceModel>> ListAsync(
        Guid accountId, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One of the account's own submissions, in any state.</summary>
    Task<OperationResult<SubmissionServiceModel>> GetAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>A new draft, written by this account and sourced <c>community</c>.</summary>
    Task<OperationResult<SubmissionServiceModel>> CreateAsync(
        Guid accountId, CreateSubmissionViewModel input, CancellationToken cancellationToken);

    /// <summary>The draft as its author saves it, from the version they read.</summary>
    Task<OperationResult<SubmissionServiceModel>> SaveAsync(
        Guid accountId, Guid recipeId, SaveSubmissionViewModel input, CancellationToken cancellationToken);

    /// <summary>Sends the draft for moderation, from the version its author read.</summary>
    Task<OperationResult<SubmissionServiceModel>> SubmitAsync(
        Guid accountId, Guid recipeId, int version, CancellationToken cancellationToken);

    /// <summary>What the parser makes of lines as their author types them. Writes nothing.</summary>
    Task<OperationResult<IngredientLinePreviewPageServiceModel>> PreviewLinesAsync(
        PreviewIngredientLinesViewModel input, CancellationToken cancellationToken);
}

internal sealed class RecipeSubmissionBusiness(
    IRecipeDataLayer recipes,
    IRecipeContentBusiness content,
    IOptions<SubmissionOptions> options,
    IClock now) : IRecipeSubmissionBusiness
{
    /// <summary>
    /// How many slugs are tried from one title before the server stops guessing. Two cooks writing "Banana bread"
    /// must both be able to write it, so the slug a title gives is the first free one — and the author never sees
    /// any of this, because a submission's slug is not theirs to choose (PC-306).
    /// </summary>
    private const int SlugAttempts = 50;

    /// <summary>
    /// How many characters every candidate keeps free for its suffix: a hyphen and eight hexadecimal characters,
    /// which is the longest of them (<c>-2</c> through <c>-50</c> are shorter).
    /// </summary>
    private const int SuffixRoom = 9;

    private SubmissionOptions Limits => options.Value;

    public async Task<OperationResult<SubmissionPageServiceModel>> ListAsync(
        Guid accountId, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > SubmissionLimits.MaxPageSize)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {SubmissionLimits.MaxPageSize}.");
        }

        (DateTimeOffset CreatedAt, Guid Id)? after = null;
        if (RecipeProblems.Trimmed(cursor) is { } given)
        {
            if (SubmissionCursor.Read(given) is not { } parsed)
            {
                return OperationError.ForField(
                    RecipeErrorCodes.RecipeInvalid,
                    "That is not a cursor.",
                    "cursor",
                    "Send the nextCursor of the page before.");
            }

            after = parsed;
        }

        var take = limit ?? SubmissionLimits.DefaultPageSize;

        // One more than asked for: whether there is another page is a fact about the data, not a count query.
        var found = await recipes.ListForAuthorAsync(accountId, after, take + 1, cancellationToken).ConfigureAwait(false);
        var page = found.Take(take).ToList();

        return new SubmissionPageServiceModel(
            [.. page.Select(RecipeMapping.ToSubmissionSummary)],
            found.Count > take ? SubmissionCursor.Write(page[^1].CreatedAt, page[^1].Id) : null,
            await AllowanceAsync(accountId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<OperationResult<SubmissionServiceModel>> GetAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken) =>
        await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false) is { } recipe
            ? RecipeMapping.ToSubmissionModel(recipe)
            : RecipeProblems.NotFound();

    public async Task<OperationResult<SubmissionServiceModel>> CreateAsync(
        Guid accountId, CreateSubmissionViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Counted from the account's own rows, before anything is written: a cook with twenty drafts in hand is
        // asked to finish one rather than told after typing a recipe out (PC-307).
        var allowance = await AllowanceAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (allowance.DraftsOpen >= allowance.DraftLimit)
        {
            return TooManyDrafts(allowance);
        }

        var checkedContent = await content.CheckAsync(
            input.Title,

            // Decided below, once the content is known to be worth writing: a title that is refused needs no slug.
            slug: null,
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

        if (!checkedContent.Succeeded)
        {
            return checkedContent.Error;
        }

        if (await PicturesAreTheAuthorsAsync(accountId, checkedContent.Value.Content, cancellationToken)
                .ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        var slug = await FreeSlugAsync(
            checkedContent.Value.Content.Title, exceptRecipeId: null, cancellationToken).ConfigureAwait(false);

        if (slug is null)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "No web address could be made from that title.",
                "title",
                "Give the recipe a title with some letters or digits in it.");
        }

        var recipeId = Guid.CreateVersion7();

        // Nothing recorded in the admin audit log: a cook writing their own recipe took no moderator's or editor's
        // action, and every action that log declares names the platform role it was taken in (PC-309).
        var written = await recipes.CreateAsync(
            recipeId,
            checkedContent.Value.Content with { Slug = slug },
            slug,

            // The author is the session's account and the source is `community`; neither is ever a request field
            // (PC-134, PC-135), which is what makes "nothing public before moderation" a property of the route.
            new RecipeOrigin(accountId, RecipeSources.Community),
            audit: null,
            cancellationToken).ConfigureAwait(false);

        if (!written)
        {
            // Another writer took the slug between the search above and the write. The author chose no slug, so
            // there is nothing for them to fix: the same request again picks the next free one (PC-306).
            return SlugRaceLost();
        }

        return await GetAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<SubmissionServiceModel>> SaveAsync(
        Guid accountId, Guid recipeId, SaveSubmissionViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var existing = await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return RecipeProblems.NotFound();
        }

        if (existing.Status != RecipeStatuses.Draft)
        {
            return NotEditable(existing.Status);
        }

        // Before anything about the content: an author whose copy is stale reads again, and is not sent away to
        // shorten a title they are about to lose anyway.
        if (existing.Version != input.Version)
        {
            return Stale();
        }

        var checkedContent = await content.CheckAsync(
            input.Title,
            slug: null,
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

        if (!checkedContent.Succeeded)
        {
            return checkedContent.Error;
        }

        if (await PicturesAreTheAuthorsAsync(accountId, checkedContent.Value.Content, cancellationToken)
                .ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        // The slug follows the title while the recipe has never been public, and the one it leaves behind is
        // dropped rather than retired, because nothing could ever have linked to a draft (PC-306). A draft is the
        // only state this route saves in, so "never been public" is the whole of the condition here; the check on
        // PublishedAt is what keeps it true if a later prompt lets a published recipe be edited from here.
        var slug = existing.PublishedAt is null
            ? await FreeSlugAsync(checkedContent.Value.Content.Title, recipeId, cancellationToken).ConfigureAwait(false)
            : null;

        var outcome = await recipes.SaveAsync(
            recipeId,
            checkedContent.Value.Content with { Slug = slug },
            input.Version,
            audit: null,
            cancellationToken,

            // The slug being replaced was never reachable, so no link depends on it.
            keepFormerSlug: false).ConfigureAwait(false);

        return outcome switch
        {
            SaveOutcome.Saved => await ReadAsync(accountId, recipeId, checkedContent.Value.Warnings, cancellationToken)
                .ConfigureAwait(false),
            SaveOutcome.Unknown => RecipeProblems.NotFound(),

            // The author chose no slug, so a collision on the server's own guess is the same request again and not
            // a reading of a recipe that moved on: those are different answers, said differently (PC-306).
            SaveOutcome.SlugTaken => SlugRaceLost(),
            _ => Stale(),
        };
    }

    public async Task<OperationResult<SubmissionServiceModel>> SubmitAsync(
        Guid accountId, Guid recipeId, int version, CancellationToken cancellationToken)
    {
        var existing = await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return RecipeProblems.NotFound();
        }

        // Already with the moderators: nothing to write, so nothing moves — not the version, and no second row in
        // the queue. Answered before the version is looked at, as a publish is, so an author whose first answer was
        // lost sees the submission rather than "read it again".
        if (existing.Status == RecipeStatuses.Submitted || existing.Status == RecipeStatuses.InReview)
        {
            return RecipeMapping.ToSubmissionModel(existing);
        }

        if (existing.Status != RecipeStatuses.Draft)
        {
            return NotSubmittable(existing.Status);
        }

        if (existing.Version != version)
        {
            return Stale();
        }

        // A moderator judges a recipe, so there has to be one. Said under the field it is about, so the form opens
        // the step that is short rather than saying "incomplete" over the whole thing.
        if (existing.IngredientGroups.All(group => group.Lines.Count == 0))
        {
            return OperationError.ForField(
                SubmissionErrorCodes.Incomplete,
                "This recipe has no ingredients yet.",
                "ingredientGroups",
                "Add what the recipe is made from before sending it.");
        }

        if (existing.StepGroups.All(group => group.Steps.Count == 0))
        {
            return OperationError.ForField(
                SubmissionErrorCodes.Incomplete,
                "This recipe has no method yet.",
                "stepGroups",
                "Add how to make it before sending it.");
        }

        var allowance = await AllowanceAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (allowance.SentToday >= allowance.DailyLimit)
        {
            return OperationError.Of(
                SubmissionErrorCodes.AllowanceExhausted,
                $"You have sent {allowance.SentToday} recipes for review in the last day, which is as many as "
                + "PantryCooks takes from one account. "
                + (allowance.ResetsAt is { } resets ? $"You can send another from {resets:u}." : "Try again later."));
        }

        return await recipes.SubmitAsync(recipeId, version, accountId, existing.Title, cancellationToken).ConfigureAwait(false)
            ? await GetAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false)
            : Stale();
    }

    public async Task<OperationResult<IngredientLinePreviewPageServiceModel>> PreviewLinesAsync(
        PreviewIngredientLinesViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var lines = input.Lines ?? [];

        if (lines.Count > SubmissionLimits.MaxPreviewLines)
        {
            return OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "That is more lines than one preview reads.",
                "lines",
                $"Ask about at most {SubmissionLimits.MaxPreviewLines} lines.");
        }

        // The same grammar and the same projection the save uses (RP.1.8), in one lookup for the whole set, so the
        // preview is what the save will store rather than a second opinion. A blank line is read as blank: a form
        // sends the line its author is halfway through, and refusing it would make the preview flicker.
        var texts = lines.Select(line => RecipeProblems.Trimmed(line) ?? string.Empty).ToList();
        var readings = texts.Select(IngredientLineGrammar.Read).ToList();

        var hits = await recipes.FindIngredientWordsAsync(
            IngredientLineParser.FormsOf(readings), cancellationToken).ConfigureAwait(false);

        var parses = readings.Select(reading => IngredientLineParser.Complete(reading, hits)).ToList();

        // And the word a cook reads for each ingredient the parser matched, so the preview says which ingredient it
        // found rather than an id. One lookup for the whole set, as the save's is.
        var ingredients = await recipes.DescribeIngredientsAsync(
            [.. parses.Select(parse => parse.IngredientId).OfType<Guid>().Distinct()],
            cancellationToken).ConfigureAwait(false);

        return new IngredientLinePreviewPageServiceModel(
        [
            .. texts.Zip(parses, (text, parse) => new IngredientLinePreviewServiceModel(
                text, RecipeMapping.ToPreviewParse(parse, ingredients))),
        ]);
    }

    /// <summary>
    /// The recipe as its author sees it, with what the write that has just finished cost them. A read carries an
    /// empty list: the warnings are a fact about one write, not about the recipe (PC-118).
    /// </summary>
    private async Task<OperationResult<SubmissionServiceModel>> ReadAsync(
        Guid accountId, Guid recipeId, IReadOnlyList<RecipeWarningServiceModel> warnings,
        CancellationToken cancellationToken) =>
        await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false) is { } recipe
            ? RecipeMapping.ToSubmissionModel(recipe, warnings)
            : RecipeProblems.NotFound();

    /// <summary>
    /// What this account has left to submit, counted from its own rows inside its own author filter: the figures the
    /// page shows and the only figures a refusal carries (<c>.claude/rules/backend.md</c>, "Limits").
    /// </summary>
    private async Task<SubmissionAllowanceServiceModel> AllowanceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var day = TimeSpan.FromDays(1);
        var since = now.UtcNow - day;

        var (openDrafts, sentSince, oldestSend) = await recipes
            .CountSubmissionsAsync(accountId, since, cancellationToken).ConfigureAwait(false);

        // A rolling window, so the count falls a day after the oldest send still in it — not a day from now. That
        // instant is when one more may be sent, which is the only thing the figure is good for (PC-307).
        return new SubmissionAllowanceServiceModel(
            openDrafts,
            Limits.MaxOpenDrafts,
            sentSince,
            Limits.MaxSubmissionsADay,
            oldestSend is { } oldest ? oldest + day : null);
    }

    /// <summary>
    /// The first slug from this title that no recipe has ever had, or null when the title yields none at all. The
    /// search is bounded: past <see cref="SlugAttempts"/> tries it stops, and a title that popular is given the
    /// recipe's own suffix rather than a longer search.
    /// </summary>
    private async Task<string?> FreeSlugAsync(string title, Guid? exceptRecipeId, CancellationToken cancellationToken)
    {
        if (RecipeSlugs.FromTitle(title) is not { } fromTitle || !RecipeSlugs.IsWellFormed(fromTitle))
        {
            return null;
        }

        // Shortened so that every candidate below, suffix and all, is still a slug: a long title must not be the
        // reason a recipe cannot be started.
        var root = Shortened(fromTitle, RecipeLengths.Slug - SuffixRoom);

        for (var attempt = 1; attempt <= SlugAttempts; attempt++)
        {
            var candidate = attempt == 1 ? root : $"{root}-{attempt}";

            if (!await recipes.IsSlugTakenAsync(candidate, exceptRecipeId, cancellationToken).ConfigureAwait(false))
            {
                return candidate;
            }
        }

        // Not a failure: a title fifty recipes already share still gets a page, under a slug nobody will guess.
        return $"{root}-{Guid.NewGuid():N}"[..(root.Length + 9)];
    }

    /// <summary>
    /// A slug cut to <paramref name="length"/> without leaving a hyphen at its end, which is not a slug.
    /// </summary>
    private static string Shortened(string slug, int length) =>
        slug.Length <= length ? slug : slug[..length].TrimEnd('-');

    /// <summary>
    /// Whether every picture this write names was uploaded by this account, or the refusal to answer with. A member
    /// shows their own photographs: naming someone else's ready asset would put a stranger's picture, and the credit
    /// they asked for, on this recipe (PC-310). The editors' routes are the editorial desk's and are not held to this.
    /// </summary>
    private async Task<OperationError?> PicturesAreTheAuthorsAsync(
        Guid accountId, RecipeContent content, CancellationToken cancellationToken)
    {
        List<(Guid AssetId, string Field)> named =
            [.. content.GalleryAssetIds.Select(assetId => (assetId, "galleryAssetIds"))];

        if (content.HeroPictureAssetId is { } hero)
        {
            named.Add((hero, "heroPictureAssetId"));
        }

        if (content.StepGroups is { } stepGroups)
        {
            named.AddRange(stepGroups
                .SelectMany((group, groupIndex) => group.Steps.Select((step, stepIndex) => (step, groupIndex, stepIndex)))
                .Where(each => each.step.PictureAssetId is not null)
                .Select(each => (
                    each.step.PictureAssetId!.Value,
                    $"stepGroups[{each.groupIndex}].steps[{each.stepIndex}].pictureAssetId")));
        }

        if (named.Count == 0)
        {
            return null;
        }

        var owners = await recipes.OwnersOfAsync(
            [.. named.Select(picture => picture.AssetId).Distinct()], cancellationToken).ConfigureAwait(false);

        foreach (var (assetId, field) in named)
        {
            if (!owners.TryGetValue(assetId, out var owner) || owner != accountId)
            {
                // The same words whether the picture is someone else's or was never there: a route that told those
                // apart would say whose pictures exist (`.claude/rules/api-contract.md`, "Shapes").
                return OperationError.ForField(
                    RecipeErrorCodes.PictureNotReady,
                    "One of the pictures is not one you uploaded and PantryCooks has finished.",
                    field,
                    "Upload it here and wait until it is ready.");
            }
        }

        return null;
    }

    private static OperationError SlugRaceLost() =>
        OperationError.Of(
            SubmissionErrorCodes.SlugRaceLost,
            "PantryCooks could not keep the recipe just then, because another recipe took its web address at the "
            + "same moment. Nothing was kept; send it again and it will take the next one.");

    private static OperationError Stale() =>
        OperationError.Of(
            RecipeErrorCodes.Stale,
            "This recipe changed somewhere else first. Read it again; nothing of this change was kept.");

    private static OperationError NotEditable(string status) =>
        OperationError.Of(
            SubmissionErrorCodes.NotEditable,
            status switch
            {
                RecipeStatuses.Submitted or RecipeStatuses.InReview =>
                    "This recipe is with the moderators, so it cannot be changed until they have read it.",
                RecipeStatuses.Published =>
                    "This recipe is published. Changes to a published recipe are reviewed as a new version, which "
                    + "PantryCooks cannot do yet.",
                _ => "This recipe is not one you can change now.",
            });

    private static OperationError NotSubmittable(string status) =>
        OperationError.Of(
            SubmissionErrorCodes.NotSubmittable,
            status switch
            {
                RecipeStatuses.Published => "This recipe is already published.",
                RecipeStatuses.Hidden =>
                    "This recipe was not published, and it is not sent again from here. Read what the moderators "
                    + "asked for.",
                _ => "This recipe is not one you can send for review now.",
            });

    private static OperationError TooManyDrafts(SubmissionAllowanceServiceModel allowance) =>
        OperationError.Of(
            SubmissionErrorCodes.TooManyDrafts,
            $"You have {allowance.DraftsOpen} recipes started and not sent, which is as many as PantryCooks keeps "
            + "for one account. Finish or send one before starting another.");
}

/// <summary>
/// The author's list's cursor: the last row's <b>creation</b> time and id, opaque to the caller. Ticks rather than a
/// formatted time, so it reads back to exactly the instant it was written from.
/// </summary>
/// <remarks>
/// Creation rather than last change, because a cursor must point at something that does not move: a draft the author
/// edits while reading the next page would otherwise jump to the top, behind the cursor, and never be answered.
/// </remarks>
internal static class SubmissionCursor
{
    public static string Write(DateTimeOffset createdAt, Guid recipeId) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{createdAt.UtcTicks}.{recipeId:N}");

    public static (DateTimeOffset CreatedAt, Guid Id)? Read(string cursor)
    {
        var parts = cursor.Split('.');

        return parts.Length == 2
            && long.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var recipeId)
                ? (new DateTimeOffset(ticks, TimeSpan.Zero), recipeId)
                : null;
    }
}
