using PantryCooks.BuildingBlocks.Ads;

namespace PantryCooks.Commerce.Domain.Managers.Ads;

/// <summary>The public pages that carry ads (MN-01, RP.4.7, PC-402). Every other page carries none.</summary>
public static class AdPages
{
    public const string Recipe = "recipe";

    public const string Article = "article";
}

/// <summary>
/// Every place an ad may be (PC-401), and so the whole of the budget: a slot is here or it does not exist.
/// </summary>
/// <remarks>
/// In code rather than configuration, because a place is a place in a page's own template, and because a budget that a
/// deployment could raise would not be one. Adding a slot is a reviewed change here and there.
/// </remarks>
public static class AdSlots
{
    /// <summary>The most one page may carry.</summary>
    public const int MaxPerPage = 2;

    /// <summary>After "About this recipe": past the ingredients, the method and the allergen labels.</summary>
    public const string RecipeMiddle = "recipe-middle";

    /// <summary>At the very end of a recipe's own column.</summary>
    public const string RecipeEnd = "recipe-end";

    /// <summary>After an article's last block, never between two.</summary>
    public const string ArticleEnd = "article-end";

    /// <summary>Each page's slots, in the order they come.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ByPage { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [AdPages.Recipe] = [RecipeMiddle, RecipeEnd],
            [AdPages.Article] = [ArticleEnd],
        };
}

/// <summary>
/// What this deployment decides about display ads: where they come from, or nothing, which is no ads (section
/// <c>Ads</c>).
/// </summary>
public sealed class AdOptions
{
    public const string SectionName = "Ads";

    /// <summary>The page every slot frames (<see cref="AdFrameAddress.ConfigurationKey"/>). Empty until a network is chosen.</summary>
    public string? FrameUrl { get; set; }
}

/// <summary>One slot a page draws.</summary>
/// <param name="Key">Which place in the page it is.</param>
/// <param name="FrameUrl">
/// What the slot frames. It carries the slot's own key and nothing else: not the page's address, not the recipe, not a
/// diet or an allergen, and nothing about who is reading. The browser adds the size it has room for.
/// </param>
public sealed record AdSlotServiceModel(string Key, string FrameUrl);

/// <summary>The slots of one page, in order; none where the deployment has no ads.</summary>
public sealed record AdSlotsServiceModel(IReadOnlyList<AdSlotServiceModel> Slots);

/// <summary>How the ads' read refuses.</summary>
public static class AdErrorCodes
{
    /// <summary>There are no ads on a page of that name.</summary>
    public const string PageInvalid = "commerce.ad-read.invalid";
}
