using System.Text.RegularExpressions;
using PantryCooks.Catalog.Contracts;

namespace PantryCooks.Recipes.Domain.Managers.Taxonomy;

/// <summary>
/// The rules for a recipe's terms (RC-06): each a key on Catalog's managed list, named once, at most
/// <see cref="RecipeTaxonomyLimits.MaxTermsPerFacet"/> to a facet, and either offered or already the recipe's.
/// Every problem is added under the path of the key it is about, so a form shows each beside its own chip.
/// </summary>
internal static partial class RecipeTaxonomyRules
{
    /// <summary>
    /// Each facet with the request field it arrives in and the word for one of its terms, in
    /// <see cref="TaxonomyFacets.All"/>'s order.
    /// </summary>
    internal static readonly IReadOnlyList<FacetField> Facets =
    [
        new(TaxonomyFacets.Cuisine, "cuisines", "cuisine", taxonomy => taxonomy.Cuisines),
        new(TaxonomyFacets.Course, "courses", "course", taxonomy => taxonomy.Courses),
        new(TaxonomyFacets.MealType, "mealTypes", "meal type", taxonomy => taxonomy.MealTypes),
        new(TaxonomyFacets.Occasion, "occasions", "occasion", taxonomy => taxonomy.Occasions),
        new(TaxonomyFacets.Season, "seasons", "season", taxonomy => taxonomy.Seasons),
        new(TaxonomyFacets.MainIngredient, "mainIngredients", "main ingredient", taxonomy => taxonomy.MainIngredients),
        new(TaxonomyFacets.Technique, "techniques", "technique", taxonomy => taxonomy.Techniques),
        new(TaxonomyFacets.Equipment, "equipment", "piece of equipment", taxonomy => taxonomy.Equipment),
    ];

    /// <summary>
    /// The keys the request names, each well formed and named once, with every problem of shape added to
    /// <paramref name="errors"/>. Whether a key is on the managed list is <see cref="Resolve"/>'s question, which needs
    /// the projection.
    /// </summary>
    /// <remarks>
    /// A null <paramref name="taxonomy"/>, or a null list in it, is a recipe with no terms of that kind: a save
    /// replaces them, so one left out is cleared (PC-131), as the times are (PC-126).
    /// </remarks>
    public static IReadOnlyList<RequestedTerm> Check(
        RecipeTaxonomyViewModel? taxonomy, List<(string Field, string Message)> errors)
    {
        var requested = new List<RequestedTerm>();
        if (taxonomy is null)
        {
            return requested;
        }

        foreach (var facet in Facets)
        {
            var keys = facet.Read(taxonomy) ?? [];
            var field = $"taxonomy.{facet.Field}";

            if (keys.Count > RecipeTaxonomyLimits.MaxTermsPerFacet)
            {
                errors.Add((field, $"Choose at most {RecipeTaxonomyLimits.MaxTermsPerFacet}."));
                continue;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var position = 0;

            for (var index = 0; index < keys.Count; index++)
            {
                var path = $"{field}[{index}]";
                var key = keys[index]?.Trim();

                if (string.IsNullOrEmpty(key))
                {
                    errors.Add((path, $"Name each {facet.Noun} by its key on PantryCooks' list."));
                    continue;
                }

                if (key.Length > TaxonomyLengths.Key || !KeyPattern().IsMatch(key))
                {
                    errors.Add((path, $"'{Shown(key)}' is not a key. A key is lower-case words joined by hyphens, such as 'middle-eastern'."));
                    continue;
                }

                if (!seen.Add(key))
                {
                    errors.Add((path, $"'{key}' is named twice. Name each {facet.Noun} once."));
                    continue;
                }

                requested.Add(new RequestedTerm(facet.Facet, key, path, ++position));
            }
        }

        return requested;
    }

    /// <summary>
    /// The terms to write, each found in the projection by its facet and key, with every problem added to
    /// <paramref name="errors"/>: a key that is not on the list, and a retired term the recipe does not already have.
    /// </summary>
    /// <param name="requested">What <see cref="Check"/> passed.</param>
    /// <param name="known">The projected terms those keys name; a key with none is not on the list.</param>
    /// <param name="held">The terms the recipe has now, which it may keep even once retired (PC-131).</param>
    /// <param name="errors">Where each problem goes.</param>
    public static IReadOnlyList<RecipeTermDraft> Resolve(
        IReadOnlyList<RequestedTerm> requested,
        IReadOnlyList<ProjectedTermRecord> known,
        IReadOnlySet<Guid> held,
        List<(string Field, string Message)> errors)
    {
        var byKey = known.ToDictionary(term => (term.Facet, term.Key));
        var drafts = new List<RecipeTermDraft>(requested.Count);
        var written = new HashSet<Guid>();
        var places = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var term in requested)
        {
            var noun = Facets.Single(facet => facet.Facet == term.Facet).Noun;

            if (!byKey.TryGetValue((term.Facet, term.Key), out var found))
            {
                // Not on the list — or not on it yet, if Catalog's event has not arrived. Recipes cannot tell those
                // apart and says the one thing it knows (.claude/rules/services.md, "Consistency").
                errors.Add((term.Path, $"'{term.Key}' is not a {noun} on PantryCooks' list."));
                continue;
            }

            if (found.State != TaxonomyTermStates.Active && !held.Contains(found.Id))
            {
                errors.Add((term.Path, $"'{term.Key}' has been retired and can no longer be added. Choose another {noun}."));
                continue;
            }

            // Two keys may now be one term, since its editors merged them (RP.4.5): the recipe has it once, in the
            // first of the two places, and the terms after it close up.
            if (written.Add(found.Id))
            {
                places[term.Facet] = places.GetValueOrDefault(term.Facet) + 1;
                drafts.Add(new RecipeTermDraft(found.Id, places[term.Facet]));
            }
        }

        return drafts;
    }

    /// <summary>A key as it can safely be repeated back: short, whatever was sent.</summary>
    private static string Shown(string key) => key.Length <= 40 ? key : key[..40] + "…";

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    /// <summary>A facet, the request field its keys arrive in, and the word for one of its terms.</summary>
    internal sealed record FacetField(
        string Facet, string Field, string Noun, Func<RecipeTaxonomyViewModel, IReadOnlyList<string?>?> Read);
}
