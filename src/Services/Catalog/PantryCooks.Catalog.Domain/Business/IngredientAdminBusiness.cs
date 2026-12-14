using PantryCooks.BuildingBlocks.Text;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Domain.Business;

/// <summary>
/// The editors' changes to the catalogue (AD-03): create, replace, retire, reinstate and merge. Every change names the
/// version it was read at, so one editor never silently overwrites another's. There is no delete: an ingredient other
/// services may refer to is never hard-deleted — it is retired, or merged into the ingredient it duplicates.
/// </summary>
internal interface IIngredientAdminBusiness
{
    Task<OperationResult<AdminIngredientPageServiceModel>> ListAsync(
        string? query, string? status, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> CreateAsync(CreateIngredientViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> SaveAsync(Guid id, SaveIngredientViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> SetStatusAsync(
        Guid id, IngredientStateViewModel input, string status, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> MergeAsync(Guid id, MergeIngredientViewModel input, CancellationToken cancellationToken);
}

internal sealed class IngredientAdminBusiness(
    IIngredientDataLayer data,
    IOptions<CatalogOptions> options,
    IClock clock,
    ILogger<IngredientAdminBusiness> logger) : IIngredientAdminBusiness
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 100;

    private const string InvalidMessage = "Check the highlighted fields.";
    private const string StaleMessage =
        "Someone else changed this ingredient since you opened it. Load it again, then make your change.";

    public async Task<OperationResult<AdminIngredientPageServiceModel>> ListAsync(
        string? query, string? status, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var errors = new List<(string, string)>();

        string? statusFilter = IngredientStatuses.Active;
        if (!string.IsNullOrWhiteSpace(status))
        {
            statusFilter = status.Trim() switch
            {
                "all" => null,
                var known when IngredientStatuses.All.Contains(known, StringComparer.Ordinal) => known,
                _ => Error(errors, "status", "Choose active, retired, merged or all."),
            };
        }

        string? afterKey = null;
        if (!string.IsNullOrEmpty(cursor) && (DecodeCursor(cursor) is not { } decoded || !IngredientRules.IsValidKey(decoded)))
        {
            errors.Add(("cursor", "Start the list again."));
        }
        else if (!string.IsNullOrEmpty(cursor))
        {
            afterKey = DecodeCursor(cursor);
        }

        if (limit is < 1 or > MaxPageSize)
        {
            errors.Add(("limit", $"Ask for between 1 and {MaxPageSize}."));
        }

        if (query?.Trim().Length > IngredientRules.QueryMaxLength)
        {
            errors.Add(("q", $"Keep it to {IngredientRules.QueryMaxLength} characters."));
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var pageSize = limit ?? DefaultPageSize;
        var rows = await data.ListAsync(statusFilter, MatchingForm.Normalize(query), afterKey, pageSize + 1,
            CatalogVocabulary.DefaultLocale, cancellationToken).ConfigureAwait(false);

        var page = rows.Take(pageSize).ToList();
        return new AdminIngredientPageServiceModel(
            [.. page.Select(row => new AdminIngredientSummaryServiceModel(row.Id, row.Key, row.Name, row.Status, row.AisleKey, row.UpdatedAt))],
            rows.Count > pageSize ? EncodeCursor(page[^1].Key) : null);
    }

    public async Task<OperationResult<AdminIngredientServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await data.FindAsync(id, cancellationToken).ConfigureAwait(false) is { } record
            ? await ToAdminAsync(record, cancellationToken).ConfigureAwait(false)
            : NotFound();

    public async Task<OperationResult<AdminIngredientServiceModel>> CreateAsync(
        CreateIngredientViewModel input, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();
        var key = input.Key?.Trim() ?? string.Empty;
        if (!IngredientRules.IsValidKey(key))
        {
            errors.Add(("key", $"Use 2 to {IngredientLimits.KeyMaxLength} lower-case letters, digits and single hyphens, such as \"red-onion\"."));
        }

        RefuseBlankMeasure(input.Measure, errors);
        var ingredientInput = new IngredientInput(
            input.Names, input.Synonyms, input.Aisle, input.Density, input.Allergens, input.Nutrition, input.Diets,
            MeasureAnswer(input.Measure));
        var draft = IngredientRules.Check(ingredientInput, options.Value.SupportedLocales, errors);
        if (errors.Count > 0 || draft is null)
        {
            return Invalid(errors);
        }

        var now = clock.UtcNow;
        var ingredientId = Guid.CreateVersion7(now);

        // Who changed the catalogue, which RP.0.9 left to this prompt (PC-62). Added here and committed by the write
        // below, so an ingredient the unique key refuses records nothing.
        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.IngredientCreated,
            AdminAuditSubject.Of(ingredientId, key),
            To: IngredientStatuses.Active);

        var result = await data.CreateAsync(ingredientId, key, draft, now, recorded, cancellationToken).ConfigureAwait(false);
        if (result.Status == IngredientWriteStatus.Saved)
        {
            logger.LogInformation("Created ingredient {IngredientKey}.", key);
        }

        return await RespondAsync(result, ingredientInput, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminIngredientServiceModel>> SaveAsync(
        Guid id, SaveIngredientViewModel input, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();
        if (input.Version is not { } version || version < 1)
        {
            errors.Add(("version", "Load the ingredient again, then make your change."));
            version = 0;
        }

        // Diets arrived after the editors' screen (RP.1.9): a save that leaves them out keeps the ingredient's own, so a
        // client that predates them cannot clear them. An empty list is what clears them.
        // The measure arrived later still (RP.2.2), and is kept the same way: left out, the answer stands;
        // `unanswered` is what clears it.
        var diets = input.Diets;
        RefuseBlankMeasure(input.Measure, errors);
        var measure = MeasureAnswer(input.Measure);

        // Read once, whether or not an omission has to be filled in: the audit row names the ingredient by its key
        // as well as its id (RP.3.1), so the log still says which ingredient after the row itself has been merged away.
        var current = await data.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (current is not null)
        {
            diets ??= [.. current.DietAnswers.Select(answer => new DietAnswerViewModel(answer.DietKey, answer.Status, answer.Source, answer.Citation))];
            measure = input.Measure is null ? current.Measure : measure;
        }

        var ingredientInput = new IngredientInput(
            input.Names, input.Synonyms, input.Aisle, input.Density, input.Allergens, input.Nutrition, diets, measure);
        var draft = IngredientRules.Check(ingredientInput, options.Value.SupportedLocales, errors);
        if (errors.Count > 0 || draft is null)
        {
            return Invalid(errors);
        }

        var recorded = new AdminAuditEntryDraft(AdminAuditActions.IngredientSaved, AdminAuditSubject.Of(id, current?.Key));

        var result = await data.SaveAsync(id, version, draft, clock.UtcNow, recorded, cancellationToken).ConfigureAwait(false);
        if (result is { Status: IngredientWriteStatus.Saved, Ingredient: { } saved })
        {
            logger.LogInformation("Saved ingredient {IngredientKey} at version {Version}.", saved.Key, saved.Version);
        }

        return await RespondAsync(result, ingredientInput, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminIngredientServiceModel>> SetStatusAsync(
        Guid id, IngredientStateViewModel input, string status, CancellationToken cancellationToken)
    {
        if (input.Version is not { } version || version < 1)
        {
            return Invalid([("version", "Load the ingredient again, then make your change.")]);
        }

        // Retire and reinstate are two actions, not one with a value: the log reads as a list of what was done.
        var existing = await data.FindAsync(id, cancellationToken).ConfigureAwait(false);
        var recorded = new AdminAuditEntryDraft(
            status == IngredientStatuses.Retired ? AdminAuditActions.IngredientRetired : AdminAuditActions.IngredientReinstated,
            AdminAuditSubject.Of(id, existing?.Key),
            From: existing?.Status,
            To: status);

        var result = await data.SetStatusAsync(id, version, status, clock.UtcNow, recorded, cancellationToken).ConfigureAwait(false);
        if (result is { Status: IngredientWriteStatus.Saved, Ingredient: { } saved })
        {
            logger.LogInformation("Ingredient {IngredientKey} is {Status} at version {Version}.", saved.Key, saved.Status, saved.Version);
        }

        return await RespondAsync(result, input: null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AdminIngredientServiceModel>> MergeAsync(
        Guid id, MergeIngredientViewModel input, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();
        if (input.Version is not { } version || version < 1)
        {
            errors.Add(("version", "Load the ingredient again, then make your change."));
            version = 0;
        }

        if (input.IntoIngredientId is not { } targetId)
        {
            errors.Add(("intoIngredientId", "Choose the ingredient to merge it into."));
            targetId = Guid.Empty;
        }

        if (input.IntoVersion is not { } targetVersion || targetVersion < 1)
        {
            errors.Add(("intoVersion", "Load the other ingredient again, then merge."));
            targetVersion = 0;
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        if (targetId == id)
        {
            return MergeInvalid("Choose a different ingredient: one cannot be merged into itself.");
        }

        if (await data.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return NotFound();
        }

        if (source.Status == IngredientStatuses.Merged)
        {
            return MergedError();
        }

        if (await data.FindAsync(targetId, cancellationToken).ConfigureAwait(false) is not { } target)
        {
            return MergeInvalid("There is no ingredient to merge it into. Choose another.");
        }

        if (target.Status != IngredientStatuses.Active)
        {
            return MergeInvalid($"\"{target.NameIn(CatalogVocabulary.DefaultLocale).Singular}\" is {target.Status}. Merge into an active ingredient.");
        }

        if (source.Version != version || target.Version != targetVersion)
        {
            return OperationError.Of(CatalogErrorCodes.Stale, StaleMessage);
        }

        // Where the two disagree about an allergen, neither is taken on trust: an editor settles it first.
        var disagreements = source.Allergens
            .Where(flag => target.Allergens.Any(other => other.AllergenKey == flag.AllergenKey && other.Status != flag.Status))
            .Select(flag => CatalogVocabulary.Allergen(flag.AllergenKey)!.LabelFor(CatalogVocabulary.DefaultLocale).Name)
            .ToList();
        if (disagreements.Count > 0)
        {
            return OperationError.Of(CatalogErrorCodes.MergeAllergenConflict,
                $"The two ingredients disagree about {string.Join(", ", disagreements)}. Make them agree, then merge.");
        }

        // The same for a diet (RP.1.9), and for answers that, put together, would contradict one another: a survivor
        // reviewed vegan merged with something made from milk is settled by an editor, never by the merge.
        var dietDisagreements = source.DietAnswers
            .Where(answer => target.DietAnswers.Any(other => other.DietKey == answer.DietKey && other.Status != answer.Status))
            .Select(answer => answer.DietKey)
            .ToList();

        var draft = MergedDraft(source, target);
        if (dietDisagreements.Count > 0 || IngredientRules.Contradictions(draft.Allergens, draft.DietAnswers).Count > 0)
        {
            var about = dietDisagreements.Count > 0 ? string.Join(", ", dietDisagreements) : "their diets and allergens together";
            return OperationError.Of(CatalogErrorCodes.MergeDietConflict,
                $"The two ingredients disagree about {about}. Make them agree, then merge.");
        }

        if (draft.Synonyms.GroupBy(synonym => synonym.Locale).Any(group => group.Count() > IngredientRules.MaxSynonymsPerLocale))
        {
            return MergeInvalid($"Together they would have more than {IngredientRules.MaxSynonymsPerLocale} synonyms. Remove some first.");
        }

        // Recorded on the ingredient that goes, naming the one it goes into: the row has to say where its words went.
        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.IngredientMerged,
            AdminAuditSubject.Of(id, source.Key),
            From: source.Status,
            To: $"{IngredientStatuses.Merged}:{target.Key}");

        var result = await data.MergeAsync(id, version, targetId, targetVersion, draft, clock.UtcNow, recorded, cancellationToken).ConfigureAwait(false);
        if (result.Status == IngredientWriteStatus.Saved)
        {
            logger.LogInformation("Merged ingredient {SourceKey} into {TargetKey}.", source.Key, target.Key);
        }

        return await RespondAsync(result, input: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// What the surviving ingredient becomes: its own names, aisle, density and links kept; the merged one's names and
    /// synonyms added as synonyms (each word once); and for each allergen, flag, aisle, density or link the survivor
    /// lacks, the merged one's, with its source.
    /// </summary>
    private static IngredientDraft MergedDraft(IngredientRecord source, IngredientRecord target)
    {
        var known = IngredientDraft.LookupKeysFor(target.Names, target.Synonyms)
            .Select(key => (key.Locale, key.Normalized))
            .ToHashSet();

        var synonyms = target.Synonyms.ToList();
        foreach (var term in source.Names.Concat(source.Synonyms))
        {
            var singularIsNew = known.Add((term.Locale, MatchingForm.Normalize(term.Singular)));
            var plural = term.Plural is { } given && known.Add((term.Locale, MatchingForm.Normalize(given))) ? given : null;

            if (singularIsNew)
            {
                synonyms.Add(new TermRecord(term.Locale, term.Singular, plural));
            }
            else if (plural is not null)
            {
                // The survivor already has the singular ("scallion"), not the plural ("scallions"): the plural comes
                // across as a word of its own, so no word of the merged ingredient is left behind.
                synonyms.Add(new TermRecord(term.Locale, plural, null));
            }
        }

        return new IngredientDraft(
            target.AisleKey ?? source.AisleKey,
            target.Names,
            synonyms,
            [.. target.Allergens.Concat(source.Allergens.Where(flag => !target.Allergens.Any(other => other.AllergenKey == flag.AllergenKey)))
                .OrderBy(flag => CatalogVocabulary.Allergens.Select(term => term.Key).ToList().IndexOf(flag.AllergenKey))],
            target.Density ?? source.Density,
            [.. target.Nutrition.Concat(source.Nutrition.Where(link => !target.Nutrition.Any(other => other.Source == link.Source)))],
            [.. target.DietAnswers.Concat(source.DietAnswers.Where(answer => !target.DietAnswers.Any(other => other.DietKey == answer.DietKey)))
                .OrderBy(answer => DietStatuses.Answerable.ToList().IndexOf(answer.DietKey))],
            target.Measure ?? source.Measure);
    }

    /// <summary>
    /// A request's measure as the rules read it (RP.2.2): <c>unanswered</c> is no answer, and anything else is checked
    /// as given.
    /// </summary>
    /// <summary>
    /// A blank measure is neither of the two things a request may mean — left out keeps the answer, <c>unanswered</c>
    /// clears it — so it is refused rather than read as either (the review's finding).
    /// </summary>
    private static void RefuseBlankMeasure(string? given, List<(string Field, string Message)> errors)
    {
        if (given is not null && string.IsNullOrWhiteSpace(given))
        {
            errors.Add(("measure", $"Choose one of: {string.Join(", ", IngredientMeasures.All)}, or {IngredientMeasureRequests.Unanswered}; leave it out to keep the answer."));
        }
    }

    private static string? MeasureAnswer(string? given) =>
        string.Equals(given?.Trim(), IngredientMeasureRequests.Unanswered, StringComparison.Ordinal) ? null : given;

    private async Task<OperationResult<AdminIngredientServiceModel>> RespondAsync(
        IngredientWriteResult result, IngredientInput? input, CancellationToken cancellationToken) => result.Status switch
        {
            IngredientWriteStatus.Saved => await ToAdminAsync(result.Ingredient!, cancellationToken).ConfigureAwait(false),
            IngredientWriteStatus.NotFound => NotFound(),
            IngredientWriteStatus.Stale => OperationError.Of(CatalogErrorCodes.Stale, StaleMessage),
            IngredientWriteStatus.Merged => MergedError(),
            IngredientWriteStatus.KeyTaken => OperationError.ForField(CatalogErrorCodes.KeyTaken,
                "Another ingredient already has that key.", "key", "Choose another key: this one is taken."),
            IngredientWriteStatus.TermTaken => TermTaken(result.TakenTerms ?? [], input),
            _ => throw new InvalidOperationException($"Unknown write status {result.Status}."),
        };

    /// <summary>Each taken word is reported on the field that holds it, naming the ingredient that has it.</summary>
    private static OperationError TermTaken(IReadOnlyList<TakenTermRecord> taken, IngredientInput? input)
    {
        var fields = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var term in taken)
        {
            var field = FieldHolding(term, input) ?? "synonyms";
            if (!fields.TryGetValue(field, out var messages))
            {
                fields[field] = messages = [];
            }

            messages.Add($"\"{term.Text}\" is already a word for {term.OwnerName} ({term.OwnerKey}). Remove it here, or merge the two.");
        }

        return new OperationError(CatalogErrorCodes.TermTaken, "Some of these words belong to another ingredient.",
            fields.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));
    }

    private static string? FieldHolding(TakenTermRecord term, IngredientInput? input)
    {
        static string? Search(IReadOnlyList<IngredientTermViewModel?>? terms, string field, TakenTermRecord taken)
        {
            for (var index = 0; index < (terms?.Count ?? 0); index++)
            {
                var given = terms![index];
                if (given?.Locale?.Trim() != taken.Locale)
                {
                    continue;
                }

                if (MatchingForm.Normalize(given.Singular) == taken.Normalized)
                {
                    return $"{field}[{index}].singular";
                }

                if (MatchingForm.Normalize(given.Plural) == taken.Normalized)
                {
                    return $"{field}[{index}].plural";
                }
            }

            return null;
        }

        return input is null ? null : Search(input.Names, "names", term) ?? Search(input.Synonyms, "synonyms", term);
    }

    private async Task<AdminIngredientServiceModel> ToAdminAsync(IngredientRecord record, CancellationToken cancellationToken)
    {
        MergedIntoServiceModel? mergedInto = null;
        if (record.MergedIntoId is { } survivorId && await data.FindAsync(survivorId, cancellationToken).ConfigureAwait(false) is { } survivor)
        {
            mergedInto = new MergedIntoServiceModel(survivor.Id, survivor.Key, survivor.NameIn(CatalogVocabulary.DefaultLocale).Singular);
        }

        return IngredientMapping.ToAdmin(record, mergedInto);
    }

    private static string EncodeCursor(string key) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(key)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? DecodeCursor(string cursor)
    {
        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
            return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string? Error(List<(string, string)> errors, string field, string message)
    {
        errors.Add((field, message));
        return null;
    }

    private static OperationError NotFound() =>
        OperationError.Of(CatalogErrorCodes.IngredientNotFound, "There is no ingredient with that id.");

    private static OperationError MergedError() =>
        OperationError.Of(CatalogErrorCodes.Merged, "This ingredient has been merged into another and is changed there.");

    private static OperationError MergeInvalid(string message) =>
        OperationError.ForField(CatalogErrorCodes.MergeInvalid, message, "intoIngredientId", message);

    private static OperationError Invalid(IEnumerable<(string Field, string Message)> errors) =>
        new(CatalogErrorCodes.IngredientInvalid, InvalidMessage, errors
            .GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
}
