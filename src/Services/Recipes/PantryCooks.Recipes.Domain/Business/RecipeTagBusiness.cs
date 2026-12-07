using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Tags;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// A moderator's override of a recipe's diet tags and allergen flags (RP.1.9, RC-07): set with a reason, cleared with
/// one, and every action appended to the recipe's tag audit (PC-151, PC-152). The computed tags are the rules' and are
/// never written; an override sits beside them.
/// </summary>
internal interface IRecipeTagBusiness
{
    /// <summary>Sets <paramref name="tagKey"/>'s override, or clears it when the state is null, as <paramref name="moderator"/>.</summary>
    Task<OperationResult<AdminRecipeServiceModel>> SetAsync(
        Guid recipeId, string tagKey, SetRecipeTagViewModel input, Guid? moderator, CancellationToken cancellationToken);

    /// <summary>The recipe's tag audit, newest first.</summary>
    Task<OperationResult<IReadOnlyList<RecipeTagAuditServiceModel>>> AuditAsync(Guid recipeId, CancellationToken cancellationToken);
}

internal sealed class RecipeTagBusiness(IRecipeDataLayer recipes, IClock clock) : IRecipeTagBusiness
{
    public async Task<OperationResult<AdminRecipeServiceModel>> SetAsync(
        Guid recipeId, string tagKey, SetRecipeTagViewModel input, Guid? moderator, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Every override and every clearing is recorded with who: a moderator's session always names an account, so
        // one that does not is a defect to stop at, never an anonymous override (PC-152).
        if (moderator is null)
        {
            throw new InvalidOperationException("A tag override is recorded with the moderator's account, and the caller has none.");
        }

        if (RecipeTagRules.Find(tagKey) is not { } tag)
        {
            return OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such tag.");
        }

        var existing = await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such recipe.");
        }

        if (existing.Version != input.Version)
        {
            return OperationError.Of(
                RecipeErrorCodes.Stale, "Someone changed this recipe since you read it. Read it again; nothing was changed.");
        }

        var errors = new List<(string Field, string Message)>();

        if (tag.Key == RecipeTagRules.DairyFree)
        {
            errors.Add(("tag", "Dairy-free follows the milk allergen. Override milk instead."));
        }

        var state = string.IsNullOrWhiteSpace(input.State) ? null : input.State.Trim();
        var states = RecipeTagStates.For(tag.Kind);
        if (state is not null && !states.Contains(state, StringComparer.Ordinal))
        {
            errors.Add(("state", $"Choose one of: {string.Join(", ", states)} — or none, to clear the override."));
        }

        var reason = input.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0)
        {
            errors.Add(("reason", "Say why: every override, and every clearing of one, is recorded with its reason."));
        }
        else if (reason.Length > RecipeTagLimits.Reason)
        {
            errors.Add(("reason", $"Use at most {RecipeTagLimits.Reason} characters."));
        }
        else if (reason.Any(character => char.IsControl(character) && character is not ('\n' or '\r')))
        {
            errors.Add(("reason", "Use letters, numbers and ordinary punctuation."));
        }

        if (errors.Count > 0)
        {
            return Invalid([.. errors]);
        }

        var tags = RecipeMapping.AdminTags(existing);
        var current = tags.Diets.Concat(tags.Allergens).Single(each => each.Key == tag.Key);

        if (state is not null && RecipeTagStates.IsPermissive(state))
        {
            // An ingredient known to contain the allergen, or not to suit the diet, is a fact about a food. It is
            // corrected where it lives — the catalogue, or the line's parse — never overruled on one recipe.
            if (RecipeTagStates.IsKnownAgainst(current.ComputedState))
            {
                return Invalid(("state",
                    $"An ingredient of this recipe is known to {(tag.Kind == RecipeTagKinds.Allergen ? "contain it" : "not suit it")}. "
                    + "Correct the ingredient in the catalogue, or the line, rather than override it."));
            }

            // Nor may a diet be said to suit while an allergen in effect says otherwise: vegan and milk.
            var allergens = tags.Allergens.ToDictionary(allergen => allergen.Key, allergen => allergen.State, StringComparer.Ordinal);
            if (RecipeTagRules.Contradicts(tag.Key, state, allergens))
            {
                return Invalid(("state",
                    $"The recipe's allergens say it is not {tag.Name.ToLowerInvariant()}: "
                    + $"{string.Join(", ", RecipeTagRules.AllergensAgainst(tag.Key).Where(allergen => allergens.GetValueOrDefault(allergen) == RecipeTagStates.Contains))}."));
            }
        }

        // Clearing an override there is none of changes nothing, so nothing is written or recorded.
        if (state is null && current.Override is null)
        {
            return RecipeMapping.ToAdminModel(existing);
        }

        var now = clock.UtcNow;
        var wanted = state is null
            ? null
            : new RecipeTagOverride
            {
                RecipeId = recipeId,
                Tag = tag.Key,
                State = state,
                Reason = reason,

                // What the lines said when the moderator looked: a permissive override holds for these lines only.
                LinesFingerprint = RecipeTagRules.Fingerprint(
                    existing.Lines, existing.IngredientFacts ?? new Dictionary<Guid, IngredientFactsRecord>()),
                ModeratorAccountId = moderator,
                SetAt = now,
            };

        var entry = new RecipeTagAuditEntry
        {
            Id = Guid.CreateVersion7(now),
            RecipeId = recipeId,
            Tag = tag.Key,
            Action = state is null ? RecipeTagAuditActions.Cleared : RecipeTagAuditActions.Set,
            FromState = current.State,
            ToState = state,
            Reason = reason,
            ActorAccountId = moderator,
            At = now,
        };

        if (!await recipes.SetTagOverrideAsync(recipeId, input.Version, wanted, entry, cancellationToken).ConfigureAwait(false))
        {
            return OperationError.Of(
                RecipeErrorCodes.Stale, "Someone changed this recipe since you read it. Read it again; nothing was changed.");
        }

        return await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false) is { } saved
            ? RecipeMapping.ToAdminModel(saved)
            : OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such recipe.");
    }

    private static OperationError Invalid(params (string Field, string Message)[] errors) =>
        new(RecipeErrorCodes.RecipeInvalid,
            "That is not an override PantryCooks can keep.",
            errors.GroupBy(error => error.Field, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));

    public async Task<OperationResult<IReadOnlyList<RecipeTagAuditServiceModel>>> AuditAsync(
        Guid recipeId, CancellationToken cancellationToken)
    {
        if (await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false) is null)
        {
            return OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such recipe.");
        }

        var entries = await recipes.ListTagAuditAsync(recipeId, cancellationToken).ConfigureAwait(false);
        return entries.Select(RecipeMapping.ToAudit).ToList();
    }
}
