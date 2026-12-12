using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Search.Contracts;

/// <summary>The Search service's names, as the rest of the platform refers to it.</summary>
public static class SearchService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "search";

    /// <summary>
    /// Its command queue (<c>.claude/rules/messaging.md</c>, "Topology"): the index's own work, written to Search's
    /// outbox and done by Search's Worker, so an index update never runs on a request thread (RP.1.13).
    /// </summary>
    public const string IndexingQueue = "search-indexing";
}

/// <summary>
/// Write these recipes into the search index as Search's copy of them now stands (RP.1.13, PC-177). Written to Search's
/// outbox in the same transaction as the copy changed — a recipe's event, a term renamed or retired — and handled by
/// the Worker. Idempotent: indexing a recipe twice writes the same document.
/// </summary>
/// <param name="RecipeIds">The recipes, at most a few hundred to a command.</param>
[IntegrationCommand("Search.IndexRecipes", 1, SearchService.IndexingQueue)]
public sealed record IndexRecipesV1(IReadOnlyList<Guid> RecipeIds) : IIntegrationCommand;

/// <summary>
/// Replace the index's synonyms with those Search's copy of Catalog's ingredients now says (RP.1.13, PC-180): every
/// active ingredient's words mean one another, so "courgette" finds a zucchini. Idempotent: the whole set is replaced.
/// </summary>
/// <param name="RequestedAt">When the change that asked for it was applied; the set is read when the command runs.</param>
[IntegrationCommand("Search.SyncSynonyms", 1, SearchService.IndexingQueue)]
public sealed record SyncSynonymsV1(DateTimeOffset RequestedAt) : IIntegrationCommand;
