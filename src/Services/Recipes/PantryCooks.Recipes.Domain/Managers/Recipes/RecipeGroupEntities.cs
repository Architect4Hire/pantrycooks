namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// One named part of a recipe's ingredients or its method — "For the sauce", "For the topping" (RC-03). The fields
/// are the same for both kinds, and the two kinds are separate tables, so an ingredient line and a step each belong
/// to exactly one group of its own kind.
/// </summary>
/// <remarks>
/// <para>
/// Groups are opt-in in the sense the rule file means (<c>.claude/rules/recipes.md</c>, "Model principles"): an
/// editor opts in by naming a group and adding another. They are not opt-in in the schema — <b>every recipe has at
/// least one group of each kind</b>, unnamed until someone names it. That is deliberate: RP.1.4's steps and
/// RP.1.8's ingredient lines then have exactly one place to belong, and there is never an ungrouped path beside the
/// grouped one.
/// </para>
/// <para>
/// A group's <see cref="Id"/> is stable for its life. Renaming a group, reordering the groups around it or deleting
/// another group never changes it, so a step's or a line's reference survives every one of those.
/// </para>
/// </remarks>
public abstract class RecipeGroup
{
    public Guid Id { get; set; }

    public Guid RecipeId { get; set; }

    /// <summary>
    /// The heading an editor typed, or null for an unnamed group. Kept as typed: a recipe with one group draws no
    /// heading, and the name is still what comes back when a second group makes a heading worth drawing.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>Its place among the recipe's groups, from 1. Contiguous: a reorder rewrites every position.</summary>
    public int Position { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A group of a recipe's ingredient lines. The lines themselves arrive with RP.1.8 (RC-02).</summary>
public sealed class RecipeIngredientGroup : RecipeGroup;

/// <summary>A group of a recipe's steps. The steps themselves arrive with RP.1.4 (RC-04).</summary>
public sealed class RecipeStepGroup : RecipeGroup;
