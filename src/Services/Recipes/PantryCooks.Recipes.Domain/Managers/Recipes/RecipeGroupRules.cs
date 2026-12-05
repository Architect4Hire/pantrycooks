namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// What a valid set of recipe groups is (RC-03), and what a valid set of ingredient lines and steps inside them is
/// (RC-02's row, RC-04) — applied the same way to a create and a save alike, so nothing reaches the schema by a
/// path that checks less.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Order is the order given: position 1 to n, contiguous, within each list, and a read always answers in
/// it.</item>
/// <item>A blank group name is an unnamed group, and a recipe may have <b>one</b> — two unnamed groups cannot be
/// told apart by anyone reading the page. Two groups may not share a name, whatever its case.</item>
/// <item>An <c>id</c> identifies a group, a line or a step the recipe already has, so a save keeps it. An id on a
/// create, an id belonging to another recipe and the same id twice are each refused (PC-114).</item>
/// <item><b>A null group list leaves the recipe's groups, lines and steps exactly as they are</b> (PC-116), and an
/// empty list clears them back to one unnamed empty group. A <c>null</c> <i>in</i> the list is refused, because it
/// is the one thing that cannot mean "the group already here".</item>
/// <item>A step may reference only lines this recipe has. One the same save removes is dropped with a warning
/// rather than refused; one that names no line of this recipe is refused (PC-118).</item>
/// </list>
/// </remarks>
internal static class RecipeGroupRules
{
    /// <summary>How many groups of one kind a recipe may have. Past this it is a document, not a recipe.</summary>
    public const int MaxGroups = 50;

    /// <summary>
    /// The ingredient groups as they will be written, in position order; <b>null to leave the recipe's groups and
    /// lines alone</b>. Never empty unless <paramref name="errors"/> has gained something, which the caller checks
    /// before it reads this at all.
    /// </summary>
    /// <param name="given">What the caller sent, or null.</param>
    /// <param name="existing">The recipe's groups now, in position order, with the lines in each.</param>
    /// <param name="errors">Collected field errors; the caller shows every one of them at once.</param>
    public static IReadOnlyList<RecipeIngredientGroupDraft>? CheckIngredientGroups(
        IReadOnlyList<RecipeIngredientGroupViewModel?>? given,
        IReadOnlyList<RecipeIngredientGroupRecord> existing,
        List<(string Field, string Message)> errors)
    {
        const string field = "ingredientGroups";

        var shells = Shells(given, [.. existing.Select(group => group.Id)], field, errors, group => group.Id, group => group.Name);
        if (shells is null)
        {
            return null;
        }

        var existingLineIds = existing.SelectMany(group => group.Lines).Select(line => line.Id).ToHashSet();
        var namedLineIds = new HashSet<Guid>();
        var drafts = new List<RecipeIngredientGroupDraft>(shells.Count);
        var total = 0;

        foreach (var shell in shells)
        {
            var givenLines = shell.Given?.Lines ?? [];
            var lines = new List<RecipeIngredientLineDraft>(givenLines.Count);

            for (var index = 0; index < givenLines.Count; index++)
            {
                var path = $"{shell.Path}.lines[{index}]";
                var line = givenLines[index];

                if (line is null)
                {
                    errors.Add((path, "Send a line here, or leave it out of the list altogether."));
                    continue;
                }

                var text = Trimmed(line.Text);
                if (text is null)
                {
                    errors.Add(($"{path}.text", "Give the ingredient line its text."));
                    continue;
                }

                if (text.Length > RecipeLengths.IngredientLineText)
                {
                    errors.Add(($"{path}.text", $"Use at most {RecipeLengths.IngredientLineText} characters."));
                    continue;
                }

                if (!CheckOwnedId(line.Id, existingLineIds, namedLineIds, $"{path}.id", "line", errors))
                {
                    continue;
                }

                lines.Add(new RecipeIngredientLineDraft(line.Id, text));
                total++;
            }

            drafts.Add(new RecipeIngredientGroupDraft(shell.Id, shell.Name, lines));
        }

        if (total > RecipeStepLimits.MaxLines)
        {
            errors.Add((field, $"Use at most {RecipeStepLimits.MaxLines} ingredient lines in all."));
        }

        return drafts;
    }

    /// <summary>
    /// The step groups as they will be written; <b>null to leave the recipe's groups and steps alone</b>.
    /// </summary>
    /// <param name="given">What the caller sent, or null.</param>
    /// <param name="existing">The recipe's step groups now, in position order, with the steps in each.</param>
    /// <param name="recipeLineIds">Every ingredient line the recipe has now: what a reference may name at all.</param>
    /// <param name="keptLineIds">
    /// The lines that survive this same save. A reference to one of <paramref name="recipeLineIds"/> that is not
    /// here is dropped and reported; a reference to anything else is refused (PC-118).
    /// </param>
    /// <param name="errors">Collected field errors.</param>
    /// <param name="warnings">What the save did anyway, which the caller answers beside the saved recipe.</param>
    public static IReadOnlyList<RecipeStepGroupDraft>? CheckStepGroups(
        IReadOnlyList<RecipeStepGroupViewModel?>? given,
        IReadOnlyList<RecipeStepGroupRecord> existing,
        IReadOnlySet<Guid> recipeLineIds,
        IReadOnlySet<Guid> keptLineIds,
        List<(string Field, string Message)> errors,
        List<RecipeWarningServiceModel> warnings)
    {
        const string field = "stepGroups";

        var shells = Shells(given, [.. existing.Select(group => group.Id)], field, errors, group => group.Id, group => group.Name);
        if (shells is null)
        {
            // The steps are left exactly as they are — but a line this save removes still takes every reference to
            // it with it, and the editor who removed the line is the one to be told (PC-118).
            WarnAboutUntouchedSteps(existing, keptLineIds, warnings);
            return null;
        }

        var existingStepIds = existing.SelectMany(group => group.Steps).Select(step => step.Id).ToHashSet();
        var namedStepIds = new HashSet<Guid>();
        var drafts = new List<RecipeStepGroupDraft>(shells.Count);
        var total = 0;

        foreach (var shell in shells)
        {
            var givenSteps = shell.Given?.Steps ?? [];
            var steps = new List<RecipeStepDraft>(givenSteps.Count);

            for (var index = 0; index < givenSteps.Count; index++)
            {
                var path = $"{shell.Path}.steps[{index}]";
                var step = givenSteps[index];

                if (step is null)
                {
                    errors.Add((path, "Send a step here, or leave it out of the list altogether."));
                    continue;
                }

                var text = Trimmed(step.Text);
                if (text is null)
                {
                    errors.Add(($"{path}.text", "Say what to do in this step."));
                    continue;
                }

                if (text.Length > RecipeLengths.StepText)
                {
                    errors.Add(($"{path}.text", $"Use at most {RecipeLengths.StepText} characters."));
                    continue;
                }

                if (step.TimerSeconds is { } seconds
                    && seconds is < RecipeStepLimits.MinTimerSeconds or > RecipeStepLimits.MaxTimerSeconds)
                {
                    errors.Add(($"{path}.timerSeconds",
                        $"A timer is between {RecipeStepLimits.MinTimerSeconds} and "
                        + $"{RecipeStepLimits.MaxTimerSeconds} seconds. A longer rest belongs in the step's words."));
                    continue;
                }

                if (!CheckOwnedId(step.Id, existingStepIds, namedStepIds, $"{path}.id", "step", errors))
                {
                    continue;
                }

                var references = References(step, recipeLineIds, keptLineIds, path, errors, warnings);
                if (references is null)
                {
                    continue;
                }

                steps.Add(new RecipeStepDraft(step.Id, text, step.PictureAssetId, step.TimerSeconds, references));
                total++;
            }

            drafts.Add(new RecipeStepGroupDraft(shell.Id, shell.Name, steps));
        }

        if (total > RecipeStepLimits.MaxSteps)
        {
            errors.Add((field, $"Use at most {RecipeStepLimits.MaxSteps} steps in all."));
        }

        return drafts;
    }

    /// <summary>
    /// The ingredient lines the save keeps, from the drafts — the ids it named. A new line has no id yet, which is
    /// why a step cannot reference one created in the same request (PC-120).
    /// </summary>
    public static HashSet<Guid> KeptLineIds(
        IReadOnlyList<RecipeIngredientGroupDraft>? drafts, IReadOnlySet<Guid> recipeLineIds) =>
        drafts is null

            // Nothing said about the ingredients: every line the recipe has stays (PC-116).
            ? [.. recipeLineIds]
            : [.. drafts.SelectMany(group => group.Lines).Select(line => line.Id).OfType<Guid>()];

    /// <summary>
    /// One step's references, in the order given; null when something about them was refused. A reference to a line
    /// this save removes is left out and reported as a warning — dropped, never dangling (RP.1.4's restriction).
    /// </summary>
    private static List<Guid>? References(
        RecipeStepViewModel step,
        IReadOnlySet<Guid> recipeLineIds,
        IReadOnlySet<Guid> keptLineIds,
        string path,
        List<(string Field, string Message)> errors,
        List<RecipeWarningServiceModel> warnings)
    {
        var given = step.IngredientLineIds;
        if (given is null || given.Count == 0)
        {
            return [];
        }

        var field = $"{path}.ingredientLineIds";

        if (given.Count > RecipeStepLimits.MaxLinesPerStep)
        {
            errors.Add((field, $"A step may use at most {RecipeStepLimits.MaxLinesPerStep} ingredient lines."));
            return null;
        }

        var references = new List<Guid>(given.Count);
        var named = new HashSet<Guid>();
        var dropped = 0;

        foreach (var lineId in given)
        {
            // Against every id named, not only the ones kept: a line the save removes is named twice just as
            // wrongly as one it keeps, and counting it as two dropped references would answer a warning where the
            // same mistake about a surviving line is refused.
            if (!named.Add(lineId))
            {
                errors.Add((field, "That ingredient line is named twice. Name each line once."));
                return null;
            }

            if (keptLineIds.Contains(lineId))
            {
                references.Add(lineId);
                continue;
            }

            if (recipeLineIds.Contains(lineId))
            {
                // The line is this recipe's and this save removes it. Dropping the reference is what the restriction
                // asks for; refusing would make deleting a line impossible until every step mentioning it is edited.
                dropped++;
                continue;
            }

            // Not a line of this recipe at all, now or in this request. Anything that really deleted it would have
            // moved the recipe's version, and the save would already have been refused as stale (PC-114).
            errors.Add((field, "That is not an ingredient line of this recipe. Name a line the recipe has."));
            return null;
        }

        if (dropped > 0)
        {
            warnings.Add(new RecipeWarningServiceModel(field, Dropped(dropped)));
        }

        return references;
    }

    /// <summary>
    /// What the steps nobody named lose when a line goes: the save does not write them, so the reference rows go
    /// with the line, and the editor who removed the line is told which steps mentioned it (PC-118).
    /// </summary>
    private static void WarnAboutUntouchedSteps(
        IReadOnlyList<RecipeStepGroupRecord> existing,
        IReadOnlySet<Guid> keptLineIds,
        List<RecipeWarningServiceModel> warnings)
    {
        var dropped = existing
            .SelectMany(group => group.Steps)
            .Sum(step => step.IngredientLineIds.Count(lineId => !keptLineIds.Contains(lineId)));

        if (dropped > 0)
        {
            warnings.Add(new RecipeWarningServiceModel("ingredientGroups", Dropped(dropped)));
        }
    }

    private static string Dropped(int count) =>
        count == 1
            ? "One step referenced an ingredient line this save removed; that reference was dropped."
            : $"{count} step references named ingredient lines this save removed; those references were dropped.";

    /// <summary>
    /// Whether an <c>id</c> on a line or a step may be taken: it has to be one of the recipe's own, and named once.
    /// </summary>
    private static bool CheckOwnedId(
        Guid? id,
        IReadOnlySet<Guid> existing,
        HashSet<Guid> named,
        string path,
        string noun,
        List<(string Field, string Message)> errors)
    {
        if (id is not { } value)
        {
            return true;
        }

        if (!existing.Contains(value))
        {
            errors.Add((path,
                existing.Count == 0
                    ? $"A new recipe's {noun}s are created with it; leave the id out."
                    : $"That {noun} is not this recipe's. Leave the id out to add a {noun}."));
            return false;
        }

        if (!named.Add(value))
        {
            errors.Add((path, $"That {noun} is named twice. Name each {noun} once."));
            return false;
        }

        return true;
    }

    /// <summary>
    /// The envelope of one group list, whichever kind: the nulls, the bounds, the ids and the names. One shell per
    /// group that will be written, in order, carrying what the caller sent for its contents.
    /// </summary>
    /// <returns>
    /// Null to leave the recipe's groups alone (PC-116), and otherwise the shells — empty, with something added to
    /// <paramref name="errors"/>, when the list itself is refused.
    /// </returns>
    private static List<GroupShell<TGiven>>? Shells<TGiven>(
        IReadOnlyList<TGiven?>? given,
        IReadOnlyList<Guid> existing,
        string field,
        List<(string Field, string Message)> errors,
        Func<TGiven, Guid?> idOf,
        Func<TGiven, string?> nameOf)
        where TGiven : class
    {
        // Nothing said about grouping at all. On a save that means "leave it alone", because what an omission would
        // destroy — the recipe's ingredients and its method — cannot be put back (PC-116). On a create there is
        // nothing to leave alone, so the recipe is created with one unnamed empty group (PC-109).
        if (given is null)
        {
            return existing.Count > 0 ? null : [new GroupShell<TGiven>(null, null, null, $"{field}[0]")];
        }

        // An explicit empty list is the one way to say "no grouping": the recipe keeps the group it had, by id, with
        // its name cleared and its contents cleared with it, because a recipe cannot have no group (PC-109).
        if (given.Count == 0)
        {
            return [new GroupShell<TGiven>(null, existing.Count > 0 ? existing[0] : null, null, $"{field}[0]")];
        }

        var before = errors.Count;

        if (given.Count > MaxGroups)
        {
            errors.Add((field, $"Use at most {MaxGroups} groups."));
            return [];
        }

        var shells = new List<GroupShell<TGiven>>(given.Count);
        var existingIds = existing.ToHashSet();
        var named = new HashSet<Guid>();

        for (var index = 0; index < given.Count; index++)
        {
            var path = $"{field}[{index}]";
            var group = given[index];

            if (group is null)
            {
                // A null in the list is not an unnamed group: the one thing it cannot mean is "the group that is
                // already here", so taking it for a new one would insert a group and delete the recipe's existing
                // unnamed one with everything in it. A caller that means an unnamed group sends an object.
                errors.Add((path, "Send a group here, or leave it out of the list altogether."));
                continue;
            }

            var name = Trimmed(nameOf(group));
            if (name is { Length: > RecipeLengths.GroupName })
            {
                errors.Add(($"{path}.name", $"Use at most {RecipeLengths.GroupName} characters."));
                continue;
            }

            if (!CheckOwnedId(idOf(group), existingIds, named, $"{path}.id", "group", errors))
            {
                continue;
            }

            shells.Add(new GroupShell<TGiven>(group, idOf(group), name, path));
        }

        if (shells.Count(shell => shell.Name is null) > 1)
        {
            errors.Add((field, "Only one group may be left unnamed; name the others."));
        }

        if (shells.Where(shell => shell.Name is not null)
            .GroupBy(shell => shell.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1) is { } twice)
        {
            errors.Add((field, $"Two groups are called '{twice.Key}'. Give each group its own name."));
        }

        return errors.Count > before ? [] : shells;
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>One group that will be written: its checked envelope, and what the caller sent for its contents.</summary>
    private sealed record GroupShell<TGiven>(TGiven? Given, Guid? Id, string? Name, string Path)
        where TGiven : class;
}
