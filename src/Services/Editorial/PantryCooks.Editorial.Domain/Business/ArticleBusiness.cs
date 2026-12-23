using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Data;
using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Business;

/// <summary>
/// What an article may be, and what a reader is told about one (ED-02, RP.4.4).
/// </summary>
/// <remarks>
/// <para>
/// An article is a piece of editorial content of kind <c>article</c>, so everything about <em>what may happen to it
/// next</em> is the workflow's and nothing here repeats it. What is this Business's is the body: which blocks an
/// article may be built from, what each may hold, and the one rule the prompt exists for — <b>a recipe block holds a
/// recipe's id and nothing else</b>, so the card a reader sees is read when the page renders.
/// </para>
/// <para>
/// The shape rules its title and standfirst are held to are <see cref="EditorialFields"/>'s, which the desk's own
/// save and a contributor's route ask too.
/// </para>
/// </remarks>
internal interface IArticleBusiness
{
    /// <summary>One article as the desk reads it, whatever state it is in.</summary>
    Task<OperationResult<ArticleDeskServiceModel>> GetAsync(
        EditorialActor actor, Guid itemId, CancellationToken cancellationToken);

    /// <summary>Saves an article's head and its whole body, from the version the caller read.</summary>
    Task<OperationResult<ArticleDeskServiceModel>> SaveAsync(
        EditorialActor actor, Guid itemId, SaveArticleViewModel input, CancellationToken cancellationToken);

    /// <summary>
    /// An article's public page, which exists only while the desk has published it. A draft, one in review, one
    /// approved and one archived all answer the same 404 as an address nobody has taken.
    /// </summary>
    Task<OperationResult<ArticlePageServiceModel>> PublicAsync(string? slug, CancellationToken cancellationToken);

    /// <summary>Every published article, for the sitemap (NF-06).</summary>
    Task<ArticleSitemapServiceModel> SitemapAsync(CancellationToken cancellationToken);
}

internal sealed class ArticleBusiness(
    IArticleDataLayer articles, IEditorialItemDataLayer items) : IArticleBusiness
{
    public async Task<OperationResult<ArticleDeskServiceModel>> GetAsync(
        EditorialActor actor, Guid itemId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        return await articles.ReadAsync(itemId, cancellationToken).ConfigureAwait(false) is { } row
            ? await DescribeAsync(row, actor, cancellationToken).ConfigureAwait(false)
            : NotFound();
    }

    public async Task<OperationResult<ArticleDeskServiceModel>> SaveAsync(
        EditorialActor actor, Guid itemId, SaveArticleViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);

        if (await articles.ReadAsync(itemId, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return NotFound();
        }

        if (EditorialAvailability.MayWrite(row.Item, actor) is { } refusal)
        {
            return refusal;
        }

        if (!string.Equals(row.Item.State, EditorialStates.Draft, StringComparison.Ordinal))
        {
            return OperationError.Of(
                EditorialErrorCodes.StateConflict,
                "This article is no longer a draft, so it cannot be changed. An editor sends it back to change it.");
        }

        if (EditorialFields.ReadTitle(input.Title) is not { } title)
        {
            return OperationError.ForField(
                ArticleErrorCodes.Invalid,
                "An article needs a title.",
                "title",
                $"Up to {EditorialLengths.Title} characters.");
        }

        if (input.Slug is not null && !EditorialSlugs.IsWellFormed(input.Slug))
        {
            return OperationError.ForField(
                ArticleErrorCodes.Invalid,
                "That is not an address.",
                "slug",
                $"Lower-case letters, digits and single hyphens, up to {EditorialLengths.Slug} characters.");
        }

        var summary = EditorialFields.Trimmed(input.Summary);

        if (EditorialFields.TooLong(summary))
        {
            return OperationError.ForField(
                ArticleErrorCodes.Invalid,
                "That standfirst is longer than the desk holds.",
                "summary",
                $"Keep it to {EditorialLengths.Summary} characters.");
        }

        if (ReadBlocks(input.Blocks, out var body) is { } badBody)
        {
            return badBody;
        }

        var written = await articles.SaveAsync(
            itemId,
            input.Version,
            title,
            input.Slug,
            summary,
            body,
            new AdminAuditEntryDraft(
                AdminAuditActions.EditorialSaved,
                AdminAuditSubject.Of(row.Item.Id, input.Slug ?? row.Item.Slug),
                From: row.Item.State,
                To: row.Item.State),
            cancellationToken).ConfigureAwait(false);

        if (written.Outcome is not EditorialWriteOutcome.Written)
        {
            return Refused(written.Outcome);
        }

        return await articles.ReadAsync(itemId, cancellationToken).ConfigureAwait(false) is { } saved
            ? await DescribeAsync(saved, actor, cancellationToken).ConfigureAwait(false)
            : NotFound();
    }

    public async Task<OperationResult<ArticlePageServiceModel>> PublicAsync(
        string? slug, CancellationToken cancellationToken)
    {
        // A malformed address is the same 404 as one nobody has taken: a public route tells a visitor nothing about
        // what the desk is working on (`.claude/rules/tenancy.md`, "Resolution").
        if (!EditorialSlugs.IsWellFormed(slug))
        {
            return NotFoundPage();
        }

        if (await articles.ReadPublishedAsync(slug!, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return NotFoundPage();
        }

        var byline = await BylineAsync(row.Item.Id, cancellationToken).ConfigureAwait(false);

        return new ArticlePageServiceModel(
            row.Item.Slug,
            row.Item.Title,
            row.Item.Summary,
            byline,
            [.. row.Blocks.Select(Describe)],
            row.Item.PublishedAt,
            row.Item.UpdatedAt);
    }

    public async Task<ArticleSitemapServiceModel> SitemapAsync(CancellationToken cancellationToken)
    {
        var published = await articles
            .PublishedAsync(ArticlePolicy.MaxSitemapEntries, cancellationToken)
            .ConfigureAwait(false);

        return new ArticleSitemapServiceModel(
            [.. published.Select(item => new ArticleSitemapEntryServiceModel(item.Slug, item.UpdatedAt))]);
    }

    /// <summary>
    /// The blocks as the table holds them, or the refusal. The ids are this layer's; the positions are the data
    /// layer's, which numbers them in the order they were given.
    /// </summary>
    private static OperationError? ReadBlocks(
        IReadOnlyList<ArticleBlockViewModel>? blocks, out IReadOnlyList<ArticleBlock>? read)
    {
        read = null;

        // Null leaves the body exactly as it is, which is what a save about the title sends; an explicit empty list
        // is what empties an article.
        if (blocks is null)
        {
            return null;
        }

        if (blocks.Count > ArticlePolicy.MaxBlocks)
        {
            return Bad("That is more blocks than one article holds.", "blocks", $"Up to {ArticlePolicy.MaxBlocks}.");
        }

        if (blocks.Count(block => string.Equals(block.Kind, ArticleBlockKinds.Recipe, StringComparison.Ordinal))
            > ArticlePolicy.MaxRecipes)
        {
            // The cards are read in one request of Search, so an article past its ceiling would draw some of its
            // cards and not others.
            return Bad(
                "That is more recipes than one article embeds.",
                "blocks",
                $"Up to {ArticlePolicy.MaxRecipes}.");
        }

        if (blocks.Count(block => string.Equals(block.Kind, ArticleBlockKinds.Product, StringComparison.Ordinal))
            > ArticlePolicy.MaxProducts)
        {
            // Read in one request of Commerce, for the same reason.
            return Bad(
                "That is more products than one article names.",
                "blocks",
                $"Up to {ArticlePolicy.MaxProducts}.");
        }

        var body = new List<ArticleBlock>(blocks.Count);

        for (var at = 0; at < blocks.Count; at++)
        {
            var block = blocks[at];

            if (!ArticleBlockKinds.IsKnown(block.Kind))
            {
                return Bad(
                    "The desk does not build an article out of that.",
                    $"blocks[{at}].kind",
                    $"Choose one of: {string.Join(", ", ArticleBlockKinds.All)}.");
            }

            if (Read(block, at, out var one) is { } bad)
            {
                return bad;
            }

            body.Add(one!);
        }

        read = body;
        return null;
    }

    /// <summary>One block as the table holds it, or the refusal. Every field a kind does not use is left null.</summary>
    private static OperationError? Read(ArticleBlockViewModel block, int at, out ArticleBlock? read)
    {
        read = null;
        var text = EditorialFields.Trimmed(block.Text);

        switch (block.Kind)
        {
            case ArticleBlockKinds.Heading:
                if (text is null || text.Length > ArticleLengths.Heading)
                {
                    return Bad(
                        "A heading needs words, and fewer than that.",
                        $"blocks[{at}].text",
                        $"Up to {ArticleLengths.Heading} characters.");
                }

                read = New(ArticleBlockKinds.Heading, text);
                return null;

            case ArticleBlockKinds.Paragraph:
                if (text is null || text.Length > ArticleLengths.Paragraph)
                {
                    return Bad(
                        "A paragraph needs words, and fewer than that.",
                        $"blocks[{at}].text",
                        $"Up to {ArticleLengths.Paragraph} characters.");
                }

                read = New(ArticleBlockKinds.Paragraph, text);
                return null;

            case ArticleBlockKinds.Note:
                if (text is null || text.Length > ArticleLengths.Note)
                {
                    return Bad(
                        "An aside needs words, and fewer than that.",
                        $"blocks[{at}].text",
                        $"Up to {ArticleLengths.Note} characters.");
                }

                read = New(ArticleBlockKinds.Note, text);
                return null;

            case ArticleBlockKinds.List:
                var items = ArticleLists.Items(block.Items is null ? block.Text : string.Join('\n', block.Items));

                if (items.Count == 0 || items.Count > ArticlePolicy.MaxListItems)
                {
                    return Bad(
                        "A list needs items, and fewer than that.",
                        $"blocks[{at}].items",
                        $"Between 1 and {ArticlePolicy.MaxListItems}.");
                }

                if (items.Any(item => item.Length > ArticleLengths.ListItem))
                {
                    return Bad(
                        "One of those items is longer than a list holds.",
                        $"blocks[{at}].items",
                        $"Up to {ArticleLengths.ListItem} characters each.");
                }

                read = new ArticleBlock
                {
                    Kind = ArticleBlockKinds.List,
                    Text = ArticleLists.Text(items),
                    Ordered = block.Ordered == true,
                };

                return null;

            case ArticleBlockKinds.Product:
                // An affiliate link, and nothing else about it (GR-09, RP.4.6): the desk picks it from Commerce's own
                // list, and one that is off or gone is not in Commerce's answer, so the page draws nothing for it.
                if (block.AffiliateLinkId is not { } linkId || linkId == Guid.Empty)
                {
                    return Bad(
                        "A product needs an affiliate link.",
                        $"blocks[{at}].affiliateLinkId",
                        "Choose one from the list.");
                }

                read = new ArticleBlock { Kind = ArticleBlockKinds.Product, AffiliateLinkId = linkId };
                return null;

            default:
                // A recipe, and nothing else about it: the title, the rating and the picture a reader sees are read
                // when the page renders, so there is nothing here to copy them into (the prompt's restriction).
                if (block.RecipeId is not { } recipeId || recipeId == Guid.Empty)
                {
                    return Bad(
                        "A recipe card needs a recipe.",
                        $"blocks[{at}].recipeId",
                        "Choose one from the search.");
                }

                read = new ArticleBlock { Kind = ArticleBlockKinds.Recipe, RecipeId = recipeId };
                return null;
        }
    }

    private static ArticleBlock New(string kind, string text) => new() { Kind = kind, Text = text };

    /// <summary>One block as a read answers it: every field its kind does not use is null.</summary>
    private static ArticleBlockServiceModel Describe(ArticleBlock block) => block.Kind switch
    {
        ArticleBlockKinds.List => new ArticleBlockServiceModel(
            block.Kind, null, ArticleLists.Items(block.Text), block.Ordered == true, null),

        ArticleBlockKinds.Recipe => new ArticleBlockServiceModel(block.Kind, null, null, null, block.RecipeId),

        ArticleBlockKinds.Product => new ArticleBlockServiceModel(
            block.Kind, null, null, null, null, block.AffiliateLinkId),

        _ => new ArticleBlockServiceModel(block.Kind, block.Text, null, null, null),
    };

    private async Task<ArticleDeskServiceModel> DescribeAsync(
        ArticleRow row, EditorialActor actor, CancellationToken cancellationToken)
    {
        var byline = await BylineAsync(row.Item.Id, cancellationToken).ConfigureAwait(false);

        return new ArticleDeskServiceModel(
            EditorialAvailability.Describe(row.Item, actor, byline),
            row.Item.ReviewNote,
            [.. row.Blocks.Select(Describe)]);
    }

    /// <summary>
    /// The names under this article's title, where the desk has published each contributor's page (ED-09, RP.4.3).
    /// </summary>
    private async Task<IReadOnlyList<ContributorBylineServiceModel>> BylineAsync(
        Guid itemId, CancellationToken cancellationToken)
    {
        var rows = await items.BylinesAsync([itemId], cancellationToken).ConfigureAwait(false);
        return EditorialAvailability.Named(rows.ToLookup(row => row.ItemId), itemId);
    }

    private static OperationError NotFound() => OperationError.Of(
        ArticleErrorCodes.NotFound, "There is no such article.");

    private static OperationError NotFoundPage() => OperationError.Of(
        ArticleErrorCodes.NotFound, "There is no article at that address.");

    private static OperationError Bad(string message, string field, string fieldMessage) =>
        OperationError.ForField(ArticleErrorCodes.Invalid, message, field, fieldMessage);

    private static OperationError Refused(EditorialWriteOutcome outcome) => outcome switch
    {
        EditorialWriteOutcome.NotFound => NotFound(),

        EditorialWriteOutcome.Stale => OperationError.ForField(
            EditorialErrorCodes.Stale,
            "Somebody else changed this article while you were reading it. Nothing was written.",
            "version",
            "Read it again and save from where it is now."),

        EditorialWriteOutcome.SlugTaken => OperationError.ForField(
            EditorialErrorCodes.SlugTaken,
            "Another article is already read at that address.",
            "slug",
            "Choose another."),

        _ => OperationError.Of(
            EditorialErrorCodes.StateConflict,
            "This article is no longer a draft. Read it again."),
    };
}
