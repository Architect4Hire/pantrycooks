using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain.Data;
using PantryCooks.Commerce.Domain.Managers.Affiliates;

namespace PantryCooks.Commerce.Domain.Business;

/// <summary>
/// Which affiliate links a public page shows (GR-09, RP.4.6). It is told what a page is about and never who is reading
/// it, so its answer cannot vary by visitor.
/// </summary>
internal interface IAffiliatePlacementBusiness
{
    /// <summary>
    /// The links for a recipe: one for each piece of equipment and each ingredient that has one, equipment first, both
    /// in the recipe's own order, at most <see cref="AffiliateLimits.MaxOnRecipe"/>.
    /// </summary>
    /// <param name="equipment">The keys of the recipe's equipment terms, comma-separated.</param>
    /// <param name="ingredients">The keys of its canonical ingredients, comma-separated.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    Task<OperationResult<AffiliateLinksServiceModel>> ForRecipeAsync(
        string? equipment, string? ingredients, CancellationToken cancellationToken);

    /// <summary>The active links among these, in the order they were asked for. One that is off is not in the answer.</summary>
    Task<OperationResult<AffiliateLinksServiceModel>> ByIdAsync(string? ids, CancellationToken cancellationToken);
}

internal sealed class AffiliatePlacementBusiness(
    IAffiliateLinkDataLayer links, ICatalogSubjectDataLayer subjects) : IAffiliatePlacementBusiness
{
    public async Task<OperationResult<AffiliateLinksServiceModel>> ForRecipeAsync(
        string? equipment, string? ingredients, CancellationToken cancellationToken)
    {
        var asked = new List<Guid>();

        foreach (var (kind, field, list) in new[]
        {
            (AffiliateSubjectKinds.Equipment, "equipment", equipment),
            (AffiliateSubjectKinds.Ingredient, "ingredients", ingredients),
        })
        {
            var keys = Parts(list);
            if (keys.Count > AffiliateLimits.MaxAsked)
            {
                return TooMany(field, AffiliateLimits.MaxAsked);
            }

            var byKey = (await subjects.FindByKeyAsync(kind, keys, cancellationToken).ConfigureAwait(false))
                .GroupBy(subject => subject.Key, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

            // A recipe may still name something Catalog has merged away: its link is the survivor's.
            asked.AddRange(keys.Where(byKey.ContainsKey).Select(key => byKey[key].MergedIntoId ?? byKey[key].Id));
        }

        var newest = await links.NewestForAsync(asked, cancellationToken).ConfigureAwait(false);
        var rows = await InOrderAsync([.. asked.Distinct().Where(newest.ContainsKey).Select(id => newest[id].Id)], cancellationToken)
            .ConfigureAwait(false);

        // A recipe keeps an ingredient Catalog has since retired, and is not sold it: what the desk says of the link.
        return Describe(rows.Where(row => row.Subject?.State == TaxonomyTermStates.Active).Take(AffiliateLimits.MaxOnRecipe));
    }

    public async Task<OperationResult<AffiliateLinksServiceModel>> ByIdAsync(string? ids, CancellationToken cancellationToken)
    {
        if (Ids(ids) is not { } asked)
        {
            return OperationError.ForField(
                AffiliateErrorCodes.ReadInvalid, "That is not a list of ids.", "ids", "Send ids separated by commas.");
        }

        return asked.Count > AffiliateLimits.MaxIds
            ? TooMany("ids", AffiliateLimits.MaxIds)
            : Describe(await InOrderAsync(asked, cancellationToken).ConfigureAwait(false));
    }

    private async Task<IReadOnlyList<AffiliateRow>> InOrderAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var found = (await links.ActiveAsync(ids, cancellationToken).ConfigureAwait(false)).ToDictionary(row => row.Link.Id);

        return [.. ids.Where(found.ContainsKey).Select(id => found[id])];
    }

    private static AffiliateLinksServiceModel Describe(IEnumerable<AffiliateRow> rows) => new(
        [.. rows.Select(row => new AffiliateLinkServiceModel(
            row.Link.Id,
            row.Link.Product,
            row.Link.Retailer,
            row.Link.Url,
            row.Link.SubjectKind,
            row.Subject?.Name ?? string.Empty))]);

    private static List<string> Parts(string? list) =>
        [.. (list ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)];

    /// <summary>The ids in a comma-separated list, or null when a part is not one: a mistyped id is refused, never skipped.</summary>
    private static List<Guid>? Ids(string? list)
    {
        var ids = new List<Guid>();
        foreach (var part in Parts(list))
        {
            if (!Guid.TryParse(part, out var id))
            {
                return null;
            }

            ids.Add(id);
        }

        return [.. ids.Distinct()];
    }

    private static OperationError TooMany(string field, int most) => OperationError.ForField(
        AffiliateErrorCodes.ReadInvalid, "That is more than one page asks for.", field, $"Ask for up to {most}.");
}
