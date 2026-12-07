namespace PantryCooks.Recipes.Domain.Managers.Tags;

/// <summary>
/// One of a recipe's diet tags or allergen flags as a page shows it (RP.1.9, RC-07). A label worked out from the
/// recipe's ingredients — never a health claim, and never a guarantee: cross-contact is not assessed, and a state that
/// is not confirmed is never "free of" or "suitable".
/// </summary>
/// <param name="Key">The tag: an allergen's key (<c>milk</c>), or a diet's (<c>vegan</c>).</param>
/// <param name="Name">The catalogue's words for it.</param>
/// <param name="State">
/// An allergen: <c>contains</c>, <c>does-not-contain</c> or <c>not-confirmed</c>. A diet: <c>suitable</c>,
/// <c>not-suitable</c> or <c>not-confirmed</c>.
/// </param>
/// <param name="Basis"><c>computed</c> from the ingredients, or a moderator's <c>override</c>.</param>
public sealed record RecipeTagServiceModel(string Key, string Name, string State, string Basis);

/// <summary>A recipe's tags: every diet and all nine allergens, always, each in its own state.</summary>
public sealed record RecipeTagsServiceModel(
    IReadOnlyList<RecipeTagServiceModel> Diets, IReadOnlyList<RecipeTagServiceModel> Allergens);

/// <summary>A moderator's override, as editors and moderators see it.</summary>
/// <param name="State">The state it sets.</param>
/// <param name="Reason">Why, in the moderator's words.</param>
/// <param name="ModeratorAccountId">Who set it, or null once their account is deleted.</param>
/// <param name="SetAt">When.</param>
/// <param name="Lapsed">
/// True for a permissive override made against lines the recipe no longer has (PC-151): it is not in effect, and the
/// computed state shows until a moderator looks again.
/// </param>
public sealed record AdminTagOverrideServiceModel(
    string State, string Reason, Guid? ModeratorAccountId, DateTimeOffset SetAt, bool Lapsed);

/// <summary>One tag as editors and moderators see it: what is in effect, what the rules computed and why.</summary>
/// <param name="Key">The tag.</param>
/// <param name="Name">Its words.</param>
/// <param name="State">The state in effect.</param>
/// <param name="Basis"><c>computed</c> or <c>override</c>.</param>
/// <param name="ComputedState">What the ingredients alone say.</param>
/// <param name="LineIds">
/// The lines behind the computed state: those that make it <c>contains</c> or <c>not-suitable</c>, or those nothing is
/// known about when it is <c>not-confirmed</c>.
/// </param>
/// <param name="NeedsNutrition">True for low-carb and high-protein, which wait for nutrition per serving (PC-150).</param>
/// <param name="Override">The override, in effect or lapsed, or null.</param>
public sealed record AdminRecipeTagServiceModel(
    string Key,
    string Name,
    string State,
    string Basis,
    string ComputedState,
    IReadOnlyList<Guid> LineIds,
    bool NeedsNutrition,
    AdminTagOverrideServiceModel? Override);

/// <summary>A recipe's tags as editors and moderators see them.</summary>
public sealed record AdminRecipeTagsServiceModel(
    IReadOnlyList<AdminRecipeTagServiceModel> Diets, IReadOnlyList<AdminRecipeTagServiceModel> Allergens);

/// <summary>
/// A moderator's override of one tag (<c>PUT /api/v1/admin/recipes/{id}/tags/{tag}</c>), from the version read.
/// </summary>
/// <param name="Version">The recipe's version, as read.</param>
/// <param name="State">The state to set, one the tag's kind has; null clears the override.</param>
/// <param name="Reason">Why. Required, setting or clearing; at most 500 characters.</param>
public sealed record SetRecipeTagViewModel(int Version, string? State = null, string? Reason = null);

/// <summary>One moderator action on a recipe's tags, from the append-only log.</summary>
public sealed record RecipeTagAuditServiceModel(
    Guid Id, string Tag, string Action, string FromState, string? ToState, string Reason, Guid? ActorAccountId, DateTimeOffset At);
