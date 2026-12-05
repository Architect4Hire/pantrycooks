namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// What a valid set of recipe groups is (RC-03), applied the same way to the ingredient groups and to the step
/// groups and to a create and a save alike, so nothing reaches the schema by a path that checks less.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Order is the order given: position 1 to n, contiguous, and a read always answers in it.</item>
/// <item>A blank name is an unnamed group, and a recipe may have <b>one</b> — two unnamed groups cannot be told
/// apart by anyone reading the page.</item>
/// <item>Two groups may not share a name, whatever its case.</item>
/// <item>An <c>id</c> identifies a group the recipe already has, so a save keeps it and everything in it. An id on
/// a create, an id of another recipe's group and the same id twice are each refused.</item>
/// <item>An empty or omitted list means one unnamed group: a recipe always has one of each kind, and a save that
/// says nothing about grouping keeps the group the recipe's lines and steps are in. A <c>null</c> <i>in</i> the
/// list is refused, because it is the one thing that cannot mean "the group already here".</item>
/// </list>
/// </remarks>
internal static class RecipeGroupRules
{
    /// <summary>How many groups of one kind a recipe may have. Past this it is a document, not a recipe.</summary>
    public const int MaxGroups = 50;

    /// <summary>
    /// The groups as they will be written, in position order, or nothing when <paramref name="errors"/> has gained
    /// something. Never empty on success.
    /// </summary>
    /// <param name="given">What the caller sent, or null.</param>
    /// <param name="existing">
    /// The ids of the groups the recipe has now, in position order — empty on a create, so any id is refused.
    /// </param>
    /// <param name="field">The field the caller's list arrived in, which error paths are built from.</param>
    /// <param name="errors">Collected field errors; the caller shows every one of them at once.</param>
    public static List<RecipeGroupDraft> Check(
        IReadOnlyList<RecipeGroupViewModel?>? given,
        IReadOnlyList<Guid> existing,
        string field,
        List<(string Field, string Message)> errors)
    {
        // Nothing said about grouping: the recipe keeps one unnamed group. The group it already has, by id, so a
        // save that leaves the field out does not throw away the lines and steps in it; a new one otherwise.
        if (given is null || given.Count == 0)
        {
            return [new RecipeGroupDraft(existing.Count > 0 ? existing[0] : null, null)];
        }

        var before = errors.Count;

        if (given.Count > MaxGroups)
        {
            errors.Add((field, $"Use at most {MaxGroups} groups."));
            return [];
        }

        var drafts = new List<RecipeGroupDraft>(given.Count);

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

            var name = string.IsNullOrWhiteSpace(group.Name) ? null : group.Name.Trim();
            if (name is { Length: > RecipeLengths.GroupName })
            {
                errors.Add(($"{path}.name", $"Use at most {RecipeLengths.GroupName} characters."));
                continue;
            }

            if (group.Id is { } id)
            {
                if (!existing.Contains(id))
                {
                    // On a create there is nothing to identify. On a save, a group another editor deleted would
                    // have moved the recipe's version and this save would already have been refused as stale, so an
                    // id that is not the recipe's is the caller's mistake rather than a race.
                    errors.Add(($"{path}.id",
                        existing.Count == 0
                            ? "A new recipe's groups are created with it; leave the id out."
                            : "That group is not this recipe's. Leave the id out to add a group."));
                    continue;
                }

                if (drafts.Any(draft => draft.Id == id))
                {
                    errors.Add(($"{path}.id", "That group is named twice. Name each group once."));
                    continue;
                }
            }

            drafts.Add(new RecipeGroupDraft(group.Id, name));
        }

        if (drafts.Count(draft => draft.Name is null) > 1)
        {
            errors.Add((field, "Only one group may be left unnamed; name the others."));
        }

        if (drafts.Where(draft => draft.Name is not null)
            .GroupBy(draft => draft.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1) is { } twice)
        {
            errors.Add((field, $"Two groups are called '{twice.Key}'. Give each group its own name."));
        }

        return errors.Count > before ? [] : drafts;
    }
}
