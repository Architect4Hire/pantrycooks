using Microsoft.EntityFrameworkCore;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>One proposal as the repository reads it, with whatever its own kind carries.</summary>
/// <param name="Kind">One of <see cref="RecipeAssistKinds"/>.</param>
/// <param name="State">One of <c>RecipeAssistStates</c>.</param>
/// <param name="TaskId">The AI task asked for, or null.</param>
/// <param name="RecipeVersionRead">The recipe's version when the help was asked for, or null.</param>
/// <param name="ModelName">What answered, or null.</param>
/// <param name="PromptTemplateId">The template it answered from, or null.</param>
/// <param name="PromptTemplateVersion">That template's version, or null.</param>
/// <param name="AnsweredAt">When the answer arrived, or null.</param>
/// <param name="FailureReason">Why there is none, or null.</param>
/// <param name="Tags">Proposed terms with the projection's own words and state.</param>
/// <param name="Lines">Proposed readings with the line's text and whether it still needs one.</param>
/// <param name="Nutrition">Per-line estimates.</param>
internal sealed record AssistProposalRow(
    string Kind,
    string State,
    Guid? TaskId,
    int? RecipeVersionRead,
    string? ModelName,
    string? PromptTemplateId,
    string? PromptTemplateVersion,
    DateTimeOffset? AnsweredAt,
    string? FailureReason,
    IReadOnlyList<AssistTagRow> Tags,
    IReadOnlyList<AssistLineRow> Lines,
    IReadOnlyList<AssistNutritionRow> Nutrition);

/// <summary>One proposed term, joined to the projection so the page has its words and its state.</summary>
internal sealed record AssistTagRow(Guid TermId, string Facet, string Key, string Name, string State, int Position);

/// <summary>One proposed reading, joined to the line so the page shows the words it is a reading of.</summary>
/// <param name="StillNeedsReading">
/// Whether this reading is still one the author could take: the line's own parse is still one the parser was unsure
/// of, <b>and</b> the line still says the words the reading was made of. False once a person has settled it, once a
/// re-parse has, or once its author has rewritten the line — in which case the reading is of words that are no
/// longer there and confirming it would name the wrong ingredient.
/// </param>
internal sealed record AssistLineRow(
    Guid IngredientLineId, string Text, Guid IngredientId, string IngredientKey, string IngredientName,
    bool StillNeedsReading);

/// <summary>One line's estimate as stored.</summary>
internal sealed record AssistNutritionRow(
    Guid IngredientLineId, bool Known, int Kcal, int ProteinGrams, int FatGrams, int CarbohydrateGrams);

/// <summary>How a write to a proposal ended.</summary>
internal enum AssistWrite
{
    /// <summary>Written.</summary>
    Written,

    /// <summary>There is no such recipe, or no such proposal of it.</summary>
    NotFound,

    /// <summary>The version the screen read is no longer the latest. Nothing was written.</summary>
    Stale,
}

/// <summary>
/// The submission-assist proposals' EF Core queries (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// A proposal hangs off its recipe and carries no account key, so these reads name the recipe and <b>not</b> the
/// account: whose it is, is whose the recipe is, and the facade has already resolved the recipe inside its author
/// before anything here is called. The one table that is the account's own —
/// <see cref="Managers.Assist.RecipeAssistRequest"/>, which the per-account limit is counted from — is
/// <c>IAccountOwned</c> and filtered by the context, and its query names the account as well.
/// </para>
/// <para>
/// Every answer-writing method is reached from an event consumer and matches on the <b>task id</b>: an answer about a
/// task this row does not expect is one the recipe has been read again since, and an older reading must never
/// overwrite a newer one.
/// </para>
/// </remarks>
internal interface IRecipeAssistRepository
{
    /// <summary>Every proposal about one recipe, with the words each one's own kind needs.</summary>
    Task<IReadOnlyList<AssistProposalRow>> ListAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// How many times this account has asked since <paramref name="since"/>, and when the oldest of those was.
    /// </summary>
    Task<(int Asks, DateTimeOffset? Oldest)> CountAsksAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the proposals named, each as <c>requested</c> with its own task id or as <c>unavailable</c> with the
    /// reason Recipes already knows, and records one ask row per kind for the limit to count.
    /// </summary>
    /// <remarks>
    /// Called inside the DataLayer's transaction, beside the commands written to the outbox: the ask and the command
    /// asking for it commit together or not at all (<c>.claude/rules/messaging.md</c>, "Publishing").
    /// </remarks>
    Task<AssistWrite> AskAsync(
        Guid recipeId,
        int version,
        Guid accountId,
        IReadOnlyList<AssistAsk> asks,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Writes a model's proposed terms onto the proposal the task named.</summary>
    Task<bool> AnswerTagsAsync(
        Guid taskId,
        IReadOnlyList<(Guid TermId, int Position)> terms,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken);

    /// <summary>Writes a model's proposed line readings onto the proposal the task named.</summary>
    Task<bool> AnswerLinesAsync(
        Guid taskId,
        IReadOnlyList<AssistLineAnswer> lines,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken);

    /// <summary>Writes a model's per-line estimates onto the proposal the task named.</summary>
    Task<bool> AnswerNutritionAsync(
        Guid taskId,
        IReadOnlyList<AssistNutritionRow> lines,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken);

    /// <summary>Records that the AI service could not answer the task, with its stable reason code.</summary>
    Task<bool> UnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken);

    /// <summary>Marks a proposal accepted or dismissed, without touching the recipe.</summary>
    Task<AssistWrite> DecideAsync(
        Guid recipeId, string kind, string state, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Appends the terms to the recipe, at the end of each facet, and marks the tags proposal accepted.
    /// </summary>
    Task<AssistWrite> AcceptTagsAsync(
        Guid recipeId,
        int version,
        IReadOnlyList<(Guid TermId, string Facet)> terms,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes each reading onto its line as a confirmed parse, and marks the line proposal accepted.
    /// </summary>
    Task<AssistWrite> AcceptLinesAsync(
        Guid recipeId,
        int version,
        IReadOnlyList<(Guid IngredientLineId, LineParse Parse)> readings,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Which recipe one task was asked about, or null when no proposal expects it.</summary>
    Task<Guid?> RecipeOfTaskAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>
    /// Every taxonomy term a recipe may be given: the projection's active ones, by facet and then key.
    /// </summary>
    /// <remarks>
    /// Read twice, by two paths that must agree. The internal read shows them to the model, and the validator holds
    /// its answer to the same set — a closed list is a list the model was shown (PC-303) — and the ask checks there
    /// is anything to show at all. A retired term is not here: it may be kept, never added (PC-131).
    /// </remarks>
    Task<IReadOnlyList<OfferedTermRow>> OfferedTermsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Whether the projection still offers one ingredient: it knows it, and it is active.
    /// </summary>
    /// <remarks>
    /// Asked of every ingredient a reading names before that reading is stored. An id in a message is trusted only
    /// because the producer's outbox wrote it, and is still checked to exist (<c>.claude/rules/messaging.md</c>); a
    /// retired ingredient is reserved rather than offered (PC-143), so a reading naming one could not be accepted
    /// and is not proposed.
    /// </remarks>
    Task<bool> IsIngredientOfferedAsync(Guid ingredientId, CancellationToken cancellationToken);
}

/// <summary>One term on offer, as the model is shown it and as an accept resolves it.</summary>
internal sealed record OfferedTermRow(Guid Id, string Facet, string Key);

/// <summary>One kind to ask for, or to record as having nothing to ask about.</summary>
/// <param name="Kind">One of <see cref="RecipeAssistKinds"/>.</param>
/// <param name="TaskId">The AI task's id, or null where Recipes is not asking.</param>
/// <param name="Reason">Why it is not asking, or null where it is.</param>
internal sealed record AssistAsk(string Kind, Guid? TaskId, string? Reason);

/// <summary>One proposed reading as it arrived, with the words it was made of.</summary>
/// <param name="IngredientLineId">The line it is a reading of.</param>
/// <param name="IngredientId">Catalog's ingredient, resolved against the projection before it got here.</param>
/// <param name="IngredientKey">That ingredient's key.</param>
/// <param name="TextFingerprint">The fingerprint of the line's text the model was shown.</param>
internal sealed record AssistLineAnswer(
    Guid IngredientLineId, Guid IngredientId, string IngredientKey, string TextFingerprint);

/// <summary>What produced one answer, as the proposal records it.</summary>
internal sealed record AssistAnswerProvenance(
    string ModelName, string PromptTemplateId, string PromptTemplateVersion, DateTimeOffset AnsweredAt);

internal sealed class RecipeAssistRepository(RecipesDbContext context) : IRecipeAssistRepository
{
    public async Task<IReadOnlyList<AssistProposalRow>> ListAsync(
        Guid recipeId, CancellationToken cancellationToken)
    {
        var proposals = await context.RecipeAssistProposals.AsNoTracking()
            .Where(proposal => proposal.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (proposals.Count == 0)
        {
            return [];
        }

        // The proposed terms with the projection's own words and state, so the page can say "no longer offered" of
        // one Catalog has retired since rather than silently dropping it (PC-131).
        var tags = await (
            from tag in context.RecipeAssistTagProposals.AsNoTracking()
            where tag.RecipeId == recipeId
            join term in context.TaxonomyTerms.AsNoTracking() on tag.TermId equals term.Id
            join name in context.TaxonomyTermNames.AsNoTracking().Where(
                    row => row.Locale == TaxonomyLocales.Default)
                on term.Id equals name.TermId into named
            from name in named.DefaultIfEmpty()
            select new
            {
                tag.Kind,
                tag.TermId,
                term.Facet,
                term.Key,
                Name = name != null ? name.Name : term.Key,
                term.State,
                tag.Position,
            }).ToListAsync(cancellationToken).ConfigureAwait(false);

        // The proposed readings with the line's own text and its parse as it stands, so a proposal of words the
        // author has since rewritten says so instead of being offered as current.
        var lines = await (
            from proposed in context.RecipeAssistLineProposals.AsNoTracking()
            where proposed.RecipeId == recipeId

            // Joined on the line **and its recipe**. A proposal row names a line by id alone, and a row that somehow
            // named a line of another recipe would otherwise put that recipe's author's words in front of this one
            // (found by the isolation audit). Nothing writes such a row today; this is what stops one being read.
            join line in context.RecipeIngredientLines.AsNoTracking()
                on new { Id = proposed.IngredientLineId, proposed.RecipeId } equals new { line.Id, line.RecipeId }
            join ingredient in context.Ingredients.AsNoTracking()
                on proposed.IngredientId equals ingredient.Id into found
            from ingredient in found.DefaultIfEmpty()
            join name in context.IngredientNames.AsNoTracking().Where(
                    row => row.Locale == IngredientLineGrammar.Locale)
                on proposed.IngredientId equals name.IngredientId into named
            from name in named.DefaultIfEmpty()
            select new
            {
                proposed.Kind,
                proposed.IngredientLineId,
                line.Text,
                proposed.IngredientId,
                proposed.IngredientKey,
                Name = name != null ? name.Singular : proposed.IngredientKey,
                LineParseStatus = line.ParseStatus,
                proposed.TextFingerprint,
            }).ToListAsync(cancellationToken).ConfigureAwait(false);

        var nutrition = await context.RecipeAssistNutritionLines.AsNoTracking()
            .Where(line => line.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return
        [
            .. proposals.Select(proposal => new AssistProposalRow(
                proposal.Kind,
                proposal.State,
                proposal.TaskId,
                proposal.RecipeVersionRead,
                proposal.ModelName,
                proposal.PromptTemplateId,
                proposal.PromptTemplateVersion,
                proposal.AnsweredAt,
                proposal.FailureReason,
                [
                    .. tags
                        .Where(tag => tag.Kind == proposal.Kind)
                        .OrderBy(tag => tag.Facet, StringComparer.Ordinal)
                        .ThenBy(tag => tag.Position)
                        .Select(tag => new AssistTagRow(
                            tag.TermId, tag.Facet, tag.Key, tag.Name, tag.State, tag.Position)),
                ],
                [
                    .. lines
                        .Where(line => line.Kind == proposal.Kind)
                        .Select(line => new AssistLineRow(
                            line.IngredientLineId,
                            line.Text,
                            line.IngredientId,
                            line.IngredientKey,
                            line.Name,
                            line.LineParseStatus == ParseStatuses.NeedsReview
                            && Contracts.RecipeAssistFingerprint.Matches(line.TextFingerprint, line.Text))),
                ],
                [
                    .. nutrition
                        .Where(line => line.Kind == proposal.Kind)
                        .Select(line => new AssistNutritionRow(
                            line.IngredientLineId,
                            line.Known,
                            line.Kcal,
                            line.ProteinGrams,
                            line.FatGrams,
                            line.CarbohydrateGrams)),
                ])),
        ];
    }

    public async Task<(int Asks, DateTimeOffset? Oldest)> CountAsksAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        // Inside the context's own filter on the caller's account, and named here as well, so a layer that passed
        // the wrong id finds nothing rather than somebody else's figures.
        var rows = context.RecipeAssistRequests.AsNoTracking()
            .Where(request => request.AccountId == accountId && request.RequestedAt >= since);

        var asks = await rows.CountAsync(cancellationToken).ConfigureAwait(false);

        var oldest = asks == 0
            ? (DateTimeOffset?)null
            : await rows.MinAsync(request => request.RequestedAt, cancellationToken).ConfigureAwait(false);

        return (asks, oldest);
    }

    public async Task<AssistWrite> AskAsync(
        Guid recipeId,
        int version,
        Guid accountId,
        IReadOnlyList<AssistAsk> asks,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null)
        {
            return AssistWrite.NotFound;
        }

        if (recipe.Version != version)
        {
            return AssistWrite.Stale;
        }

        foreach (var ask in asks)
        {
            // Asking again replaces what was there: a cook who has rewritten the recipe wants a reading of what it
            // says now, and two readings of one kind would be two answers to one question.
            var existing = await context.RecipeAssistProposals
                .Include(proposal => proposal.Tags)
                .Include(proposal => proposal.Lines)
                .Include(proposal => proposal.Nutrition)
                .SingleOrDefaultAsync(
                    proposal => proposal.RecipeId == recipeId && proposal.Kind == ask.Kind, cancellationToken)
                .ConfigureAwait(false);

            if (existing is null)
            {
                existing = new RecipeAssistProposal { RecipeId = recipeId, Kind = ask.Kind };
                context.RecipeAssistProposals.Add(existing);
            }
            else
            {
                existing.Tags.Clear();
                existing.Lines.Clear();
                existing.Nutrition.Clear();
            }

            existing.State = ask.TaskId is null
                ? Contracts.RecipeAssistStates.Unavailable
                : Contracts.RecipeAssistStates.Requested;
            existing.TaskId = ask.TaskId;
            existing.RequestedAt = now;
            existing.RecipeVersionRead = version;
            existing.FailureReason = ask.Reason;
            existing.ModelName = null;
            existing.PromptTemplateId = null;
            existing.PromptTemplateVersion = null;
            existing.AnsweredAt = null;
            existing.DecidedAt = null;
            existing.Version++;

            // One row per ask, append-only: this is what the per-account limit counts, and a replaced proposal row
            // would count a loop on one recipe as a single ask (PC-307's reasoning).
            context.RecipeAssistRequests.Add(new RecipeAssistRequest
            {
                Id = Guid.CreateVersion7(now),
                RecipeId = recipeId,
                Kind = ask.Kind,
                AccountId = accountId,
                RequestedAt = now,
            });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return AssistWrite.Written;
    }

    public Task<bool> AnswerTagsAsync(
        Guid taskId,
        IReadOnlyList<(Guid TermId, int Position)> terms,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken) =>
        AnswerAsync(taskId, provenance, (proposal, _) =>
        {
            foreach (var (termId, position) in terms)
            {
                proposal.Tags.Add(new RecipeAssistTagProposal
                {
                    RecipeId = proposal.RecipeId,
                    Kind = proposal.Kind,
                    TermId = termId,
                    Position = position,
                });
            }

            return Task.CompletedTask;
        }, cancellationToken);

    public Task<bool> AnswerLinesAsync(
        Guid taskId,
        IReadOnlyList<AssistLineAnswer> lines,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken) =>
        AnswerAsync(taskId, provenance, async (proposal, ct) =>
        {
            // Only a line of this proposal's own recipe. The AI service answers with the ids it was given, so a
            // foreign one is a defect somewhere rather than an attack — but a stored row naming another recipe's
            // line would put that author's words in front of this one, and the database's own foreign key is on the
            // line alone (found by the isolation audit).
            var own = await context.RecipeIngredientLines.AsNoTracking()
                .Where(line => line.RecipeId == proposal.RecipeId)
                .Select(line => line.Id)
                .ToListAsync(ct).ConfigureAwait(false);

            foreach (var line in lines.Where(line => own.Contains(line.IngredientLineId)))
            {
                proposal.Lines.Add(new RecipeAssistLineProposal
                {
                    RecipeId = proposal.RecipeId,
                    Kind = proposal.Kind,
                    IngredientLineId = line.IngredientLineId,
                    IngredientId = line.IngredientId,
                    IngredientKey = line.IngredientKey,
                    TextFingerprint = line.TextFingerprint,
                });
            }
        }, cancellationToken);

    public Task<bool> AnswerNutritionAsync(
        Guid taskId,
        IReadOnlyList<AssistNutritionRow> lines,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken) =>
        AnswerAsync(taskId, provenance, (proposal, _) =>
        {
            foreach (var line in lines)
            {
                proposal.Nutrition.Add(new RecipeAssistNutritionLine
                {
                    RecipeId = proposal.RecipeId,
                    Kind = proposal.Kind,
                    IngredientLineId = line.IngredientLineId,
                    Known = line.Known,
                    Kcal = line.Kcal,
                    ProteinGrams = line.ProteinGrams,
                    FatGrams = line.FatGrams,
                    CarbohydrateGrams = line.CarbohydrateGrams,
                });
            }

            return Task.CompletedTask;
        }, cancellationToken);

    public async Task<bool> UnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken)
    {
        var proposal = await Expecting(taskId, cancellationToken).ConfigureAwait(false);

        if (proposal is null)
        {
            return false;
        }

        proposal.State = Contracts.RecipeAssistStates.Unavailable;

        // Bounded to the column, because a code too long to store would fail the whole handler at SaveChanges and
        // dead-letter the one message that says the work could not be done (PC-285's shape).
        proposal.FailureReason = RecipeAssistLengths.Bounded(reason);
        proposal.Version++;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<AssistWrite> DecideAsync(
        Guid recipeId, string kind, string state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var proposal = await context.RecipeAssistProposals
            .SingleOrDefaultAsync(
                row => row.RecipeId == recipeId && row.Kind == kind, cancellationToken).ConfigureAwait(false);

        if (proposal is null)
        {
            return AssistWrite.NotFound;
        }

        proposal.State = state;
        proposal.DecidedAt = now;

        // Decided, so no answer is expected any more: an answer still in flight finds no proposal waiting for it
        // and is ignored rather than reopening one the author has settled.
        proposal.TaskId = null;
        proposal.Version++;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return AssistWrite.Written;
    }

    public async Task<AssistWrite> AcceptTagsAsync(
        Guid recipeId,
        int version,
        IReadOnlyList<(Guid TermId, string Facet)> terms,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null)
        {
            return AssistWrite.NotFound;
        }

        if (recipe.Version != version)
        {
            return AssistWrite.Stale;
        }

        var held = await context.RecipeTaxonomyTerms
            .Where(term => term.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Appended at the end of their own facet, keeping the editor's order: the first cuisine named is still the
        // one the recipe is most, and an accepted suggestion goes after what its author chose themselves.
        var heldIds = held.Select(term => term.TermId).ToHashSet();
        var facets = await context.TaxonomyTerms.AsNoTracking()
            .Where(term => heldIds.Contains(term.Id))
            .Select(term => new { term.Id, term.Facet })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var byFacet = facets.ToDictionary(term => term.Id, term => term.Facet);

        foreach (var (termId, facet) in terms)
        {
            if (heldIds.Contains(termId))
            {
                continue;
            }

            var next = held
                .Where(term => byFacet.GetValueOrDefault(term.TermId) == facet)
                .Select(term => term.Position)
                .DefaultIfEmpty(0)
                .Max() + 1;

            var row = new RecipeTaxonomyTerm { RecipeId = recipeId, TermId = termId, Position = next };
            context.RecipeTaxonomyTerms.Add(row);
            held.Add(row);
            byFacet[termId] = facet;
            heldIds.Add(termId);
        }

        await AcceptAsync(recipe, RecipeAssistKinds.Tags, now, cancellationToken).ConfigureAwait(false);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return AssistWrite.Written;
    }

    public async Task<AssistWrite> AcceptLinesAsync(
        Guid recipeId,
        int version,
        IReadOnlyList<(Guid IngredientLineId, LineParse Parse)> readings,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null)
        {
            return AssistWrite.NotFound;
        }

        if (recipe.Version != version)
        {
            return AssistWrite.Stale;
        }

        foreach (var (lineId, parse) in readings)
        {
            var line = await context.RecipeIngredientLines
                .SingleOrDefaultAsync(
                    row => row.Id == lineId && row.RecipeId == recipeId, cancellationToken).ConfigureAwait(false);

            if (line is null)
            {
                // The line has gone since the proposal was made. Not a refusal: the rest of the readings are still
                // the author's to accept, and a reading of a line nobody has is nothing.
                continue;
            }

            RecipeRepository.WriteParse(line, parse, now);
        }

        await AcceptAsync(recipe, RecipeAssistKinds.Lines, now, cancellationToken).ConfigureAwait(false);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return AssistWrite.Written;
    }

    public Task<bool> IsIngredientOfferedAsync(Guid ingredientId, CancellationToken cancellationToken) =>
        context.Ingredients.AsNoTracking()
            .AnyAsync(
                ingredient => ingredient.Id == ingredientId && ingredient.State == IngredientStates.Active,
                cancellationToken);

    public async Task<IReadOnlyList<OfferedTermRow>> OfferedTermsAsync(CancellationToken cancellationToken) =>
        await context.TaxonomyTerms.AsNoTracking()
            .Where(term => term.State == TaxonomyTermStates.Active)
            .OrderBy(term => term.Facet)
            .ThenBy(term => term.Key)
            .Select(term => new OfferedTermRow(term.Id, term.Facet, term.Key))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Guid?> RecipeOfTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        await context.RecipeAssistProposals.AsNoTracking()
            .Where(proposal => proposal.TaskId == taskId)
            .Select(proposal => (Guid?)proposal.RecipeId)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// The proposal the task was asked for, or null when none expects it — which an answer about a recipe since read
    /// again, and one about a recipe since deleted, both look like.
    /// </summary>
    private Task<RecipeAssistProposal?> Expecting(Guid taskId, CancellationToken cancellationToken) =>
        context.RecipeAssistProposals
            .Include(proposal => proposal.Tags)
            .Include(proposal => proposal.Lines)
            .Include(proposal => proposal.Nutrition)
            .SingleOrDefaultAsync(proposal => proposal.TaskId == taskId, cancellationToken);

    private async Task<bool> AnswerAsync(
        Guid taskId,
        AssistAnswerProvenance provenance,
        Func<RecipeAssistProposal, CancellationToken, Task> write,
        CancellationToken cancellationToken)
    {
        var proposal = await Expecting(taskId, cancellationToken).ConfigureAwait(false);

        // Only a proposal that is still waiting for this answer. One the author has already accepted or put aside is
        // settled, and a late delivery that reopened it would offer a cook a suggestion they had already decided
        // about — with a second accept writing it onto the recipe again (found by both reviews).
        if (proposal is null || proposal.State != Contracts.RecipeAssistStates.Requested)
        {
            return false;
        }

        proposal.Tags.Clear();
        proposal.Lines.Clear();
        proposal.Nutrition.Clear();
        await write(proposal, cancellationToken).ConfigureAwait(false);

        proposal.State = Contracts.RecipeAssistStates.Ready;
        proposal.ModelName = provenance.ModelName;
        proposal.PromptTemplateId = provenance.PromptTemplateId;
        proposal.PromptTemplateVersion = provenance.PromptTemplateVersion;
        proposal.AnsweredAt = provenance.AnsweredAt;
        proposal.FailureReason = null;
        proposal.Version++;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Marks the proposal accepted and moves the recipe on, so the author's next save names the version this write
    /// left behind. Both in the one <c>SaveChanges</c> its caller makes: a recipe that took the terms and a proposal
    /// that still read <c>ready</c> would offer a cook the suggestion they had already accepted.
    /// </summary>
    private async Task AcceptAsync(Recipe recipe, string kind, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var proposal = await context.RecipeAssistProposals
            .SingleOrDefaultAsync(
                row => row.RecipeId == recipe.Id && row.Kind == kind, cancellationToken).ConfigureAwait(false);

        if (proposal is not null)
        {
            proposal.State = Contracts.RecipeAssistStates.Accepted;
            proposal.DecidedAt = now;
            proposal.Version++;
        }

        recipe.UpdatedAt = now;
        recipe.Version++;
    }
}
