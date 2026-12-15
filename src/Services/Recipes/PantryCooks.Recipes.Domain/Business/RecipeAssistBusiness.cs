using Microsoft.Extensions.Options;
using PantryCooks.Ai.Contracts;
using PantryCooks.Catalog.Contracts;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// What a member may ask a model about a recipe of their own, and what becomes of its answer (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything here is a proposal.</b> Nothing a model answered reaches the recipe until its author accepts it, and
/// accepting goes through this Business to the one write that does it — a term appended to the recipe's taxonomy, a
/// reading confirmed onto its line. There is no path from an arriving answer to a recipe, which is what makes
/// "proposals only" a property of the code rather than a rule to remember.
/// </para>
/// <para>
/// <b>Only a draft, and only its author's.</b> Every operation resolves the recipe inside the account that asked, as
/// every other submission route does, and a recipe that is with the moderators or public is refused: there is nothing
/// to propose changes to that its author could take.
/// </para>
/// </remarks>
internal interface IRecipeAssistBusiness
{
    /// <summary>Every proposal about one of the account's own drafts, with what it has left to ask for.</summary>
    Task<OperationResult<RecipeAssistServiceModel>> ReadAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Asks for the draft to be read over, from the version its author read.</summary>
    Task<OperationResult<RecipeAssistServiceModel>> AskAsync(
        Guid accountId, Guid recipeId, int version, CancellationToken cancellationToken);

    /// <summary>Takes one proposal onto the recipe, from the version its author read.</summary>
    Task<OperationResult<RecipeAssistServiceModel>> AcceptAsync(
        Guid accountId, Guid recipeId, string kind, int version, CancellationToken cancellationToken);

    /// <summary>Puts one proposal aside, touching no recipe.</summary>
    Task<OperationResult<RecipeAssistServiceModel>> DismissAsync(
        Guid accountId, Guid recipeId, string kind, CancellationToken cancellationToken);

    /// <summary>
    /// One member's own draft as the AI service reads it, with the candidates its own matcher found for every line
    /// the parser was unsure of. Null when there is no such draft of that account's.
    /// </summary>
    Task<RecipeAssistDraftV1?> DescribeDraftAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken);

    /// <summary>Stores a model's proposed terms, where a proposal is still waiting for them.</summary>
    Task ProposeTagsAsync(RecipeTagsProposedV1 answer, CancellationToken cancellationToken);

    /// <summary>Stores a model's proposed line readings, by the same rule.</summary>
    Task ProposeLinesAsync(RecipeLineParsesProposedV1 answer, CancellationToken cancellationToken);

    /// <summary>Stores a model's per-line estimates, by the same rule.</summary>
    Task ProposeNutritionAsync(RecipeNutritionEstimatedV1 answer, CancellationToken cancellationToken);

    /// <summary>Records that the AI service could not do a piece of work this service asked for.</summary>
    Task UnavailableAsync(AiTaskFailedV1 failure, CancellationToken cancellationToken);
}

internal sealed class RecipeAssistBusiness(
    IRecipeAssistDataLayer assist,
    IRecipeDataLayer recipes,
    IOptions<RecipeAssistOptions> options,
    IClock now) : IRecipeAssistBusiness
{
    private RecipeAssistOptions Limits => options.Value;

    public async Task<OperationResult<RecipeAssistServiceModel>> ReadAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken)
    {
        var recipe = await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false);

        return recipe is null
            ? RecipeProblems.NotFound()
            : await DescribeAsync(accountId, recipe, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<RecipeAssistServiceModel>> AskAsync(
        Guid accountId, Guid recipeId, int version, CancellationToken cancellationToken)
    {
        var recipe = await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false);

        if (recipe is null)
        {
            return RecipeProblems.NotFound();
        }

        if (!Limits.Enabled)
        {
            return OperationError.Of(
                RecipeAssistErrorCodes.NotOffered,
                "PantryCooks is not reading recipes over just now.");
        }

        if (recipe.Status != RecipeStatuses.Draft)
        {
            return NotEditable(recipe.Status);
        }

        if (recipe.Version != version)
        {
            return Stale();
        }

        var current = await assist.ListAsync(recipeId, cancellationToken).ConfigureAwait(false);

        if (current.Any(proposal => proposal.State == RecipeAssistStates.Requested))
        {
            // One ask at a time for one recipe. A second would spend the allowance twice for one answer, and the
            // first answer to arrive would be overwritten by the second whichever reading it was made of.
            return OperationError.Of(
                RecipeAssistErrorCodes.AlreadyAsked,
                "PantryCooks is already reading this recipe over.");
        }

        var asks = await DecideAsksAsync(recipe, cancellationToken).ConfigureAwait(false);
        var window = TimeSpan.FromDays(1);
        var (asksToday, oldest) = await assist
            .CountAsksAsync(accountId, now.UtcNow - window, cancellationToken).ConfigureAwait(false);

        // Counted from the account's own rows, before anything is written, and the refusal carries the caller's own
        // figures and nobody else's (`.claude/rules/backend.md`, "Limits"). Every kind counts, asked for or recorded
        // as having nothing to ask about, because each is one row the author made.
        if (asksToday + asks.Count > Limits.MaxAsksADay)
        {
            return OperationError.Of(
                RecipeAssistErrorCodes.AllowanceExhausted,
                $"You have asked PantryCooks to read a recipe over {asksToday} times in the last day, which is as "
                + "much as it does for one account. "
                + (oldest is { } first ? $"You can ask again from {first + window:u}." : "Try again later."));
        }

        var written = await assist
            .AskAsync(recipeId, version, accountId, asks, cancellationToken)
            .ConfigureAwait(false);

        return written switch
        {
            AssistWrite.Written => await ReadAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false),
            AssistWrite.NotFound => RecipeProblems.NotFound(),
            _ => Stale(),
        };
    }

    public async Task<OperationResult<RecipeAssistServiceModel>> AcceptAsync(
        Guid accountId, Guid recipeId, string kind, int version, CancellationToken cancellationToken)
    {
        if (!RecipeAssistKinds.IsKnown(kind))
        {
            return RecipeProblems.NotFound();
        }

        var recipe = await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false);

        if (recipe is null)
        {
            return RecipeProblems.NotFound();
        }

        if (recipe.Status != RecipeStatuses.Draft)
        {
            return NotEditable(recipe.Status);
        }

        if (recipe.Version != version)
        {
            return Stale();
        }

        var proposals = await assist.ListAsync(recipeId, cancellationToken).ConfigureAwait(false);
        var proposal = proposals.FirstOrDefault(row => row.Kind == kind);

        if (proposal is null || proposal.State != RecipeAssistStates.Ready)
        {
            return NothingToAccept();
        }

        var outcome = kind switch
        {
            RecipeAssistKinds.Tags =>
                await AcceptTagsAsync(recipe, proposal, cancellationToken).ConfigureAwait(false),
            RecipeAssistKinds.Lines =>
                await AcceptLinesAsync(recipe, proposal, cancellationToken).ConfigureAwait(false),

            // The estimate is the proposal: there is nothing to write onto the recipe, because every figure a cook
            // reads is worked out from these rows on each read and stored nowhere. Accepting is what makes it the
            // recipe's own estimate rather than a suggestion still on offer.
            _ => proposal.Nutrition.Count == 0
                ? (AssistWrite?)null
                : await assist
                    .DecideAsync(recipeId, kind, RecipeAssistStates.Accepted, cancellationToken)
                    .ConfigureAwait(false),
        };

        return outcome switch
        {
            null => NothingToAccept(),
            AssistWrite.Written => await ReadAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false),
            AssistWrite.NotFound => RecipeProblems.NotFound(),
            _ => Stale(),
        };
    }

    public async Task<OperationResult<RecipeAssistServiceModel>> DismissAsync(
        Guid accountId, Guid recipeId, string kind, CancellationToken cancellationToken)
    {
        if (!RecipeAssistKinds.IsKnown(kind))
        {
            return RecipeProblems.NotFound();
        }

        var recipe = await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false);

        if (recipe is null)
        {
            return RecipeProblems.NotFound();
        }

        // No version: putting a suggestion aside changes nothing about the recipe, so there is no reading of it to
        // be stale against.
        var written = await assist
            .DecideAsync(recipeId, kind, RecipeAssistStates.Dismissed, cancellationToken)
            .ConfigureAwait(false);

        return written == AssistWrite.NotFound
            ? NothingToAccept()
            : await ReadAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<RecipeAssistDraftV1?> DescribeDraftAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken)
    {
        var recipe = await recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false);

        // A draft and nothing else. A recipe with the moderators, a published one and one this account did not write
        // all answer the same way, so no caller can tell an inaccessible recipe from a missing one.
        if (recipe is null || recipe.Status != RecipeStatuses.Draft)
        {
            return null;
        }

        var candidates = await CandidatesAsync(recipe, cancellationToken).ConfigureAwait(false);
        var offered = await assist.OfferedTermsAsync(cancellationToken).ConfigureAwait(false);

        var number = 0;

        return new RecipeAssistDraftV1(
            recipe.Id,
            recipe.AuthorAccountId,
            recipe.Status,
            recipe.Version,
            recipe.Title,
            recipe.Summary,
            recipe.Facts.Servings,
            [
                .. recipe.Lines.Select(line => new RecipeAssistLineV1(
                    line.Id,
                    line.Text,
                    line.Parse?.Parse.Status,
                    line.Parse?.Parse.Reasons ?? [],
                    candidates.GetValueOrDefault(line.Id, []))),
            ],
            [.. recipe.StepGroups.SelectMany(group => group.Steps).Select(step => new RecipeAssistStepV1(++number, step.Text))],
            [.. offered.Select(term => new RecipeAssistTermV1(term.Facet, term.Key))],
            [.. recipe.Terms.Select(term => new RecipeAssistTermV1(term.Facet, term.Key))]);
    }

    public async Task ProposeTagsAsync(RecipeTagsProposedV1 answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);

        // Catalog's ids, resolved here against Recipes' own projection: the model answered with keys, and a key the
        // projection does not offer — one retired since, or one this copy has not heard of — is not stored, because
        // an accept would refuse it anyway (PC-131).
        var offered = await assist.OfferedTermsAsync(cancellationToken).ConfigureAwait(false);
        var byKey = offered.ToDictionary(term => (term.Facet, term.Key), term => term.Id);

        var terms = answer.Terms
            .Where(term => byKey.ContainsKey((term.Facet, term.Key)))
            .Select(term => (TermId: byKey[(term.Facet, term.Key)], term.Position))
            .DistinctBy(term => term.TermId)
            .ToList();

        await assist.AnswerTagsAsync(
            answer.TaskId,
            terms,
            new AssistAnswerProvenance(
                answer.ModelName, answer.PromptTemplateId, answer.PromptTemplateVersion, answer.ProposedAt),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task ProposeLinesAsync(RecipeLineParsesProposedV1 answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);

        // The ingredient each reading names, checked against Recipes' own projection rather than believed: an id in
        // a message is trusted only because the producer's outbox wrote it, and is still checked to exist
        // (`.claude/rules/messaging.md`, "Consuming"). One the projection does not offer — unknown here, or retired
        // since the candidates were found — is not proposed, because accepting it would confirm an ingredient
        // PantryCooks no longer offers onto a line, and from there into the recipe's allergen flags.
        var named = await recipes.DescribeIngredientsAsync(
            [.. answer.Lines.Select(line => line.IngredientId).Distinct()],
            cancellationToken).ConfigureAwait(false);

        var offered = await OfferedIngredientsAsync(named.Keys, cancellationToken).ConfigureAwait(false);

        await assist.AnswerLinesAsync(
            answer.TaskId,
            [.. answer.Lines
                .DistinctBy(line => line.IngredientLineId)
                .Where(line => offered.Contains(line.IngredientId))
                .Select(line => new AssistLineAnswer(
                    line.IngredientLineId,
                    line.IngredientId,
                    named[line.IngredientId].Key,
                    line.TextFingerprint))],
            new AssistAnswerProvenance(
                answer.ModelName, answer.PromptTemplateId, answer.PromptTemplateVersion, answer.ProposedAt),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Which of these ingredients the projection still offers: known, and active.</summary>
    private async Task<HashSet<Guid>> OfferedIngredientsAsync(
        IEnumerable<Guid> ingredientIds, CancellationToken cancellationToken)
    {
        var active = new HashSet<Guid>();

        foreach (var id in ingredientIds)
        {
            if (await assist.IsIngredientOfferedAsync(id, cancellationToken).ConfigureAwait(false))
            {
                active.Add(id);
            }
        }

        return active;
    }

    public async Task ProposeNutritionAsync(RecipeNutritionEstimatedV1 answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);

        await assist.AnswerNutritionAsync(
            answer.TaskId,
            [.. answer.Lines
                .DistinctBy(line => line.IngredientLineId)
                .Select(line => new AssistNutritionRow(
                    line.IngredientLineId,
                    line.Known,
                    line.Kcal,
                    line.ProteinGrams,
                    line.FatGrams,
                    line.CarbohydrateGrams))],
            new AssistAnswerProvenance(
                answer.ModelName, answer.PromptTemplateId, answer.PromptTemplateVersion, answer.EstimatedAt),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task UnavailableAsync(AiTaskFailedV1 failure, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(failure);

        // The subscription is filtered to the event rather than to the kind, so another service's capability may be
        // delivered here. One naming a kind that is not one of these three, or a task no proposal expects, is
        // completed and ignored (`.claude/rules/messaging.md`: a consumer ignores what it does not handle).
        if (!RecipeAssistKinds.IsKnown(failure.Kind))
        {
            return;
        }

        await assist.UnavailableAsync(failure.TaskId, failure.Reason, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Which of the three to ask for, and which to record as having nothing to ask about.
    /// </summary>
    /// <remarks>
    /// Recipes decides this because Recipes knows the recipe: a question with no content in it must not spend a
    /// cook's AI allowance, and an empty answer the author cannot act on is worth less than a sentence saying what
    /// to do instead. The AI service refuses the same three cases itself, for the race where the draft changed
    /// between the ask and the run.
    /// </remarks>
    private async Task<IReadOnlyList<AssistAsk>> DecideAsksAsync(
        RecipeRecord recipe, CancellationToken cancellationToken)
    {
        var offered = await assist.OfferedTermsAsync(cancellationToken).ConfigureAwait(false);

        // The terms the recipe does not already have, which is exactly what the AI service will offer the model: a
        // recipe already carrying every term there is has nothing to be suggested, and asking would spend an ask to
        // be told so.
        var held = recipe.Terms.Select(term => term.TermId).ToHashSet();
        var offerable = offered.Count(term => !held.Contains(term.Id));

        return
        [
            Ask(
                RecipeAssistKinds.Tags,
                offerable > 0 && offerable <= RecipeAssistLimits.MaxTermsOffered,
                RecipeAssistReasons.NoTermsOffered),

            // A line the parser settled needs no second reading, and one it has not parsed yet is the sweep's to
            // parse before anybody reads it over.
            //
            // Whether any of those lines has a candidate to choose between is **not** asked here: finding out means
            // running the matcher over every unread line, which is the internal read's own work, and the AI service
            // refuses a recipe with no candidates before it calls a provider — so the cost of not knowing is one ask
            // row and no allowance at all.
            Ask(
                RecipeAssistKinds.Lines,
                recipe.Lines.Any(line => line.Parse?.Parse.Status == ParseStatuses.NeedsReview),
                RecipeAssistReasons.NoLinesNeedReading),

            Ask(
                RecipeAssistKinds.Nutrition,
                recipe.Facts.Servings is > 0,
                RecipeAssistReasons.ServingsMissing),
        ];

        // Version 7, so the AI service's task rows are made in time order, as it expects of an asker's id.
        static AssistAsk Ask(string kind, bool worthAsking, string reason) =>
            worthAsking
                ? new AssistAsk(kind, Guid.CreateVersion7(), null)
                : new AssistAsk(kind, null, reason);
    }

    /// <summary>
    /// The candidates for every line the parser was unsure of, in one lookup for the whole recipe.
    /// </summary>
    /// <remarks>
    /// The same grammar and the same projection a save's parse uses (RP.1.8), so the shortlist a model is offered is
    /// drawn from the same reading of the line that made it uncertain in the first place.
    /// </remarks>
    private async Task<Dictionary<Guid, IReadOnlyList<RecipeAssistCandidateV1>>> CandidatesAsync(
        RecipeRecord recipe, CancellationToken cancellationToken)
    {
        var unread = recipe.Lines
            .Where(line => line.Parse?.Parse.Status == ParseStatuses.NeedsReview)
            .Take(RecipeAssistLimits.MaxLinesRead)
            .ToList();

        if (unread.Count == 0)
        {
            return [];
        }

        var readings = unread.Select(line => IngredientLineGrammar.Read(line.Text)).ToList();

        // Every form the shortlist may be drawn from, in one lookup for the whole recipe: the grammar's own forms
        // and each word of each item, which is the looser question a person would ask (IngredientCandidates).
        var hits = await recipes
            .FindIngredientWordsAsync(
                [.. readings.SelectMany(IngredientCandidates.FormsOf).Distinct(StringComparer.Ordinal)],
                cancellationToken)
            .ConfigureAwait(false);

        var shortlists = unread
            .Zip(readings, (line, reading) => (line.Id, Ids: IngredientCandidates.For(reading, hits)))
            .ToList();

        var described = await recipes.DescribeIngredientsAsync(
            [.. shortlists.SelectMany(shortlist => shortlist.Ids).Distinct()],
            cancellationToken).ConfigureAwait(false);

        return shortlists.ToDictionary(
            shortlist => shortlist.Id,
            shortlist => (IReadOnlyList<RecipeAssistCandidateV1>)
            [
                .. shortlist.Ids
                    .Where(described.ContainsKey)
                    .Select(id => new RecipeAssistCandidateV1(id, described[id].Key, described[id].Name)),
            ]);
    }

    private async Task<AssistWrite> AcceptTagsAsync(
        RecipeRecord recipe, AssistProposalRow proposal, CancellationToken cancellationToken)
    {
        var held = recipe.Terms.Select(term => term.TermId).ToHashSet();
        var perFacet = recipe.Terms
            .GroupBy(term => term.Facet, StringComparer.Ordinal)
            .ToDictionary(facet => facet.Key, facet => facet.Count(), StringComparer.Ordinal);

        var taking = new List<(Guid TermId, string Facet)>();

        foreach (var tag in proposal.Tags.OrderBy(tag => tag.Facet, StringComparer.Ordinal).ThenBy(tag => tag.Position))
        {
            // A term Catalog has retired since may be kept, never added (PC-131), and one the recipe already has is
            // nothing to add. Neither refuses the accept: the rest of the suggestion is still the author's to take.
            if (tag.State != TaxonomyTermStates.Active || !held.Add(tag.TermId))
            {
                continue;
            }

            var count = perFacet.GetValueOrDefault(tag.Facet);

            if (count >= RecipeTaxonomyLimits.MaxTermsPerFacet)
            {
                continue;
            }

            perFacet[tag.Facet] = count + 1;
            taking.Add((tag.TermId, tag.Facet));
        }

        return taking.Count == 0

            // Nothing left to take — every suggestion is already on the recipe, or retired. Put aside rather than
            // refused, so the panel stops offering what it cannot give.
            ? await assist
                .DecideAsync(recipe.Id, RecipeAssistKinds.Tags, RecipeAssistStates.Accepted, cancellationToken)
                .ConfigureAwait(false)
            : await assist
                .AcceptTagsAsync(recipe.Id, recipe.Version, taking, cancellationToken)
                .ConfigureAwait(false);
    }

    private async Task<AssistWrite> AcceptLinesAsync(
        RecipeRecord recipe, AssistProposalRow proposal, CancellationToken cancellationToken)
    {
        var lines = recipe.Lines.ToDictionary(line => line.Id);
        var readings = new List<(Guid IngredientLineId, LineParse Parse)>();

        foreach (var proposed in proposal.Lines)
        {
            if (!lines.TryGetValue(proposed.IngredientLineId, out var line)
                || line.Parse?.Parse is not { } parse
                || parse.Status != ParseStatuses.NeedsReview
                || !proposed.StillNeedsReading)
            {
                // The line has gone; or a person or a re-parse has settled it since; or **its author has rewritten
                // it**, so the reading is of words that are no longer there. The last is the one that matters: a
                // reading of "2 cups flour or oat flour" accepted onto a line now reading "1 cup almond milk or oat
                // milk" is still needs-review and would otherwise pass, confirming flour onto the almond-milk line
                // — from which RP.1.9 would answer that the recipe contains no nuts (found by the AI-safety review).
                // Not a reason to refuse the rest: the other readings are still the author's to take.
                continue;
            }

            // The author's own reading, which is what `confirmed` has always meant (PC-145): everything the parser
            // read of the line is kept, the ingredient is the one they accepted, and no reason for doubt survives a
            // person saying what the line says.
            readings.Add((proposed.IngredientLineId, parse with
            {
                Status = ParseStatuses.Confirmed,
                Confidence = 100,
                Reasons = [],
                IngredientId = proposed.IngredientId,
                ParserVersion = null,
            }));
        }

        return readings.Count == 0
            ? await assist
                .DecideAsync(recipe.Id, RecipeAssistKinds.Lines, RecipeAssistStates.Accepted, cancellationToken)
                .ConfigureAwait(false)
            : await assist
                .AcceptLinesAsync(recipe.Id, recipe.Version, readings, cancellationToken)
                .ConfigureAwait(false);
    }

    /// <summary>
    /// Every proposal about the recipe, the three kinds always present, with what the account has left to ask for.
    /// </summary>
    /// <remarks>
    /// Three rows whether or not any was asked for, so a page draws the same three panels and reasons about no
    /// absences: one nobody has asked for reads <c>not-requested</c>.
    /// </remarks>
    private async Task<RecipeAssistServiceModel> DescribeAsync(
        Guid accountId, RecipeRecord recipe, CancellationToken cancellationToken)
    {
        var proposals = await assist.ListAsync(recipe.Id, cancellationToken).ConfigureAwait(false);
        var (asksToday, _) = await assist
            .CountAsksAsync(accountId, now.UtcNow - TimeSpan.FromDays(1), cancellationToken).ConfigureAwait(false);

        return new RecipeAssistServiceModel(
            recipe.Id,
            recipe.Version,
            Limits.Enabled && recipe.Status == RecipeStatuses.Draft && asksToday < Limits.MaxAsksADay,
            asksToday,
            Limits.MaxAsksADay,
            [
                .. RecipeAssistKinds.All.Select(kind =>
                    Describe(kind, proposals.FirstOrDefault(row => row.Kind == kind), recipe)),
            ]);
    }

    private static RecipeAssistProposalServiceModel Describe(
        string kind, AssistProposalRow? proposal, RecipeRecord recipe)
    {
        if (proposal is null)
        {
            return new RecipeAssistProposalServiceModel(
                kind, RecipeAssistStates.NotRequested, null, null, true, null, null, [], [], null);
        }

        var answered = proposal.State is RecipeAssistStates.Ready or RecipeAssistStates.Accepted;

        return new RecipeAssistProposalServiceModel(
            kind,
            proposal.State,
            answered ? RecipeAssistLabel.Read : null,
            answered
                ? RecipeAssistLabel.Describe(
                    proposal.ModelName, proposal.PromptTemplateId, proposal.PromptTemplateVersion)
                : null,
            proposal.RecipeVersionRead is null || proposal.RecipeVersionRead == recipe.Version,
            proposal.FailureReason,
            proposal.AnsweredAt,
            [
                .. proposal.Tags.Select(tag => new RecipeAssistTagServiceModel(
                    tag.Facet, tag.Key, tag.Name, tag.State == TaxonomyTermStates.Active)),
            ],
            [
                .. proposal.Lines.Select(line => new RecipeAssistLineServiceModel(
                    line.IngredientLineId, line.Text, line.IngredientKey, line.IngredientName,
                    line.StillNeedsReading)),
            ],
            kind == RecipeAssistKinds.Nutrition
                ? RecipeNutritionEstimate.PerServing(
                    [
                        .. proposal.Nutrition.Select(line =>
                            (line.Known, line.Kcal, line.ProteinGrams, line.FatGrams, line.CarbohydrateGrams)),
                    ],
                    recipe.Lines.Count,
                    recipe.Facts.Servings)
                : null);
    }

    private static OperationError NotEditable(string status) =>
        OperationError.Of(
            RecipeAssistErrorCodes.NotEditable,
            status switch
            {
                RecipeStatuses.Submitted or RecipeStatuses.InReview =>
                    "This recipe is with the moderators, so there is nothing to change on it.",
                RecipeStatuses.Published => "This recipe is already on PantryCooks.",
                _ => "This recipe can no longer be changed.",
            });

    private static OperationError NothingToAccept() =>
        OperationError.Of(
            RecipeAssistErrorCodes.NothingToAccept,
            "There is nothing here to take. Read the recipe again to see where this has got to.");

    private static OperationError Stale() =>
        OperationError.Of(
            RecipeErrorCodes.Stale,
            "This recipe changed somewhere else first. Read it again; nothing of this change was kept.");
}
