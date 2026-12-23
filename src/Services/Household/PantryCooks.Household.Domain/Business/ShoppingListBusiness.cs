using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Household.Domain.Data;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Household.Domain.Managers.Catalog;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Domain.Managers.Stores;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Business;

/// <summary>
/// A household's shopping list (SL-01, RP.5.2): what goes on it from a recipe, and ticking off and taking off what is
/// there. Everybody in the household may do all of it, because a shared list is what a household is for.
/// </summary>
internal interface IShoppingListBusiness
{
    Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListServiceModel>> GetAsync(Guid listId, CancellationToken cancellationToken);

    Task<OperationResult<AddedToListServiceModel>> AddRecipeAsync(
        Guid listId, AddRecipeToListViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AddedToListServiceModel>> AddItemAsync(
        Guid listId, AddItemToListViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListLineServiceModel>> CheckAsync(
        Guid listId, Guid lineId, CheckShoppingLineViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListServiceModel>> CheckLinesAsync(
        Guid listId, CheckShoppingLinesViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListServiceModel>> RemoveLinesAsync(
        Guid listId, RemoveShoppingLinesViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListServiceModel>> ChooseStoreAsync(
        Guid listId, ChooseStoreViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListSummaryServiceModel>> CreateListAsync(ShoppingListNameViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListSummaryServiceModel>> RenameListAsync(
        Guid listId, ShoppingListNameViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> DeleteListAsync(Guid listId, CancellationToken cancellationToken);
}

internal sealed class ShoppingListBusiness(
    IShoppingListDataLayer lists,
    IRecipeShoppingGateway recipes,
    ICatalogCopyDataLayer catalog,
    IStoreDataLayer stores,
    HouseholdContext household,
    IClock clock,
    ILogger<ShoppingListBusiness> logger) : IShoppingListBusiness
{
    public async Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(CancellationToken cancellationToken)
    {
        var made = await lists.EnsureListsAsync(household.Require().HouseholdId, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        var lines = (await lists.HouseholdLinesAsync(cancellationToken).ConfigureAwait(false)).ToLookup(line => line.ListId);

        // Counted as each list reads, so the drawer's "3 things to buy" is what the list page shows (RP.5.3).
        return new ShoppingListsServiceModel([.. made.Select(list =>
        {
            var entries = ShoppingListMerge.Items([.. lines[list.Id]]).SelectMany(item => item.Entries).ToList();
            return new ShoppingListSummaryServiceModel(
                list.Id, list.Name, entries.Count(entry => !entry.Checked), entries.Count(entry => entry.Checked));
        })]);
    }

    public async Task<OperationResult<ShoppingListServiceModel>> GetAsync(Guid listId, CancellationToken cancellationToken) =>
        await lists.FindAsync(listId, cancellationToken).ConfigureAwait(false) is { } list
            ? await ReadAsync(list, await lists.LinesAsync(listId, cancellationToken).ConfigureAwait(false), cancellationToken)
                .ConfigureAwait(false)
            : ListNotFound();

    public async Task<OperationResult<AddedToListServiceModel>> AddRecipeAsync(
        Guid listId, AddRecipeToListViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = household.Require();

        var chosen = (input.LineIds ?? []).Distinct().ToList();
        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (input.RecipeId is not { } recipeId || recipeId == Guid.Empty)
        {
            problems["recipeId"] = ["Say which recipe."];
        }

        if (chosen.Count == 0)
        {
            problems["lineIds"] = ["Choose at least one ingredient."];
        }
        else if (chosen.Count > ShoppingListLimits.MaxLinesFromOneRecipe)
        {
            problems["lineIds"] = [$"Choose at most {ShoppingListLimits.MaxLinesFromOneRecipe} ingredients."];
        }

        if (problems.Count > 0)
        {
            return new OperationError(ShoppingListErrorCodes.Invalid, "Check what was sent.", problems);
        }

        if (await lists.FindAsync(listId, cancellationToken).ConfigureAwait(false) is null)
        {
            return ListNotFound();
        }

        var read = await recipes.ReadAsync(input.RecipeId!.Value, input.Servings, input.Units, cancellationToken).ConfigureAwait(false);
        switch (read.Status)
        {
            case RecipeReadStatus.NotFound:
                return OperationError.Of(ShoppingListErrorCodes.RecipeNotFound, "That recipe is not on PantryCooks any more.");
            case RecipeReadStatus.Refused:
                // Recipes does not say which of the two it refused, so neither field is blamed for the other.
                return OperationError.Of(
                    ShoppingListErrorCodes.Invalid,
                    "That serving count or measuring system can't be used. Choose one the recipe page offers.");
            case RecipeReadStatus.Unavailable:
                return OperationError.Of(
                    ShoppingListErrorCodes.RecipesUnavailable,
                    "We couldn't read the recipe just now. Nothing was added; try again in a moment.");
        }

        var recipe = read.Recipe!;
        var byId = recipe.Lines.ToDictionary(line => line.LineId);
        if (chosen.Any(id => !byId.ContainsKey(id)))
        {
            return OperationError.Of(
                ShoppingListErrorCodes.RecipeChanged,
                "This recipe has changed since you opened it. Open it again, and add what it says now.");
        }

        // In the recipe's own order, whatever order they were ticked in, a tick apart so the list keeps that order.
        var now = clock.UtcNow;
        var keep = chosen.ToHashSet();
        var added = recipe.Lines
            .Where(line => keep.Contains(line.LineId))
            .Select((line, index) => ToLine(line, recipe, listId, scope, now.AddTicks(index)))
            .ToList();

        switch (await lists.AddAsync(listId, added, cancellationToken).ConfigureAwait(false))
        {
            case AddLinesOutcome.ListNotFound:
                return ListNotFound();
            case AddLinesOutcome.Full:
                return OperationError.Of(
                    ShoppingListErrorCodes.Full,
                    $"That is more than the list holds ({ShoppingListLimits.MaxLines} things). Tick off or remove some first.");
        }

        logger.LogInformation("Added {Count} lines from recipe {RecipeId} to list {ListId}.", added.Count, recipe.RecipeId, listId);
        var after = await GetAsync(listId, cancellationToken).ConfigureAwait(false);
        return after.Succeeded ? new AddedToListServiceModel(added.Count, after.Value) : after.Error;
    }

    /// <summary>
    /// One thing a cook typed (SL-07, RP.5.6): their words, kept as they wrote them, amount and all. It is an ingredient
    /// only when the cook chose one for it — then it is listed under that ingredient, in its aisle, beside what recipes
    /// asked for — and otherwise it stands alone in "other", paper towels and dish soap included. Nothing about the words
    /// is matched, parsed or added up here.
    /// </summary>
    public async Task<OperationResult<AddedToListServiceModel>> AddItemAsync(
        Guid listId, AddItemToListViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = household.Require();

        if (GivenName.Tidy(input.Text, ShoppingListLimits.Typed) is not { } text)
        {
            return new OperationError(
                ShoppingListErrorCodes.Invalid,
                "Check what was sent.",
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["text"] = [$"Say what to add, in at most {ShoppingListLimits.Typed} characters."],
                });
        }

        if (await lists.FindAsync(listId, cancellationToken).ConfigureAwait(false) is null)
        {
            return ListNotFound();
        }

        (string Key, string Name)? ingredient = null;
        if (!string.IsNullOrWhiteSpace(input.IngredientKey))
        {
            ingredient = input.IngredientKey.Length <= CatalogCopyLimits.Key
                ? await catalog.IngredientAsync(input.IngredientKey, cancellationToken).ConfigureAwait(false)
                : null;
            if (ingredient is null)
            {
                return new OperationError(
                    ShoppingListErrorCodes.IngredientUnknown,
                    "We can't put that on the list as an ingredient just now. Add it as you wrote it instead.",
                    new Dictionary<string, string[]>(StringComparer.Ordinal)
                    {
                        ["ingredientKey"] = ["That ingredient is not one the list knows."],
                    });
            }
        }

        var now = clock.UtcNow;
        var line = new ShoppingListLine
        {
            Id = Guid.CreateVersion7(now),
            HouseholdId = scope.HouseholdId,
            ListId = listId,
            Label = text,
            IngredientKey = ingredient?.Key,
            IngredientName = ingredient is { Name: var name } ? Cut(name, ShoppingListLimits.IngredientName) : null,
            AddedAt = now,
            AddedByAccountId = scope.AccountId,
        };

        switch (await lists.AddAsync(listId, [line], cancellationToken).ConfigureAwait(false))
        {
            case AddLinesOutcome.ListNotFound:
                return ListNotFound();
            case AddLinesOutcome.Full:
                return OperationError.Of(
                    ShoppingListErrorCodes.Full,
                    $"The list holds {ShoppingListLimits.MaxLines} things already. Tick off or remove some first.");
        }

        logger.LogInformation("Added a typed line to list {ListId}, {Matched}.", listId, ingredient is null ? "as words" : "as an ingredient");
        var after = await GetAsync(listId, cancellationToken).ConfigureAwait(false);
        return after.Succeeded ? new AddedToListServiceModel(1, after.Value) : after.Error;
    }

    public async Task<OperationResult<ShoppingListLineServiceModel>> CheckAsync(
        Guid listId, Guid lineId, CheckShoppingLineViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!await lists.CheckAsync(listId, lineId, input.Checked, household.Require().AccountId, clock.UtcNow, cancellationToken)
            .ConfigureAwait(false))
        {
            return LineNotFound();
        }

        var line = (await lists.LinesAsync(listId, cancellationToken).ConfigureAwait(false)).SingleOrDefault(row => row.Id == lineId);
        return line is null
            ? LineNotFound()
            : ToServiceModel(line, await lists.MemberNamesAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<OperationResult> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken) =>
        await lists.RemoveAsync(listId, lineId, cancellationToken).ConfigureAwait(false)
            ? OperationResult.Success
            : LineNotFound();

    public async Task<OperationResult<ShoppingListServiceModel>> CheckLinesAsync(
        Guid listId, CheckShoppingLinesViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (Chosen(input.LineIds) is not { } chosen)
        {
            return LinesInvalid();
        }

        if (await lists.FindAsync(listId, cancellationToken).ConfigureAwait(false) is null)
        {
            return ListNotFound();
        }

        // Somebody else may have taken one of them off since the page read it; the rest are ticked. None left is said.
        return await lists.CheckManyAsync(listId, chosen, input.Checked, household.Require().AccountId, clock.UtcNow, cancellationToken)
            .ConfigureAwait(false) == 0
            ? LineNotFound()
            : await GetAsync(listId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<ShoppingListServiceModel>> RemoveLinesAsync(
        Guid listId, RemoveShoppingLinesViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (Chosen(input.LineIds) is not { } chosen)
        {
            return LinesInvalid();
        }

        if (await lists.FindAsync(listId, cancellationToken).ConfigureAwait(false) is null)
        {
            return ListNotFound();
        }

        // A line somebody else took off first is as gone as the cook wanted it.
        await lists.RemoveManyAsync(listId, chosen, cancellationToken).ConfigureAwait(false);
        return await GetAsync(listId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<ShoppingListServiceModel>> ChooseStoreAsync(
        Guid listId, ChooseStoreViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await stores.ChooseAsync(household.Require().HouseholdId, listId, input.StoreId, cancellationToken).ConfigureAwait(false) switch
        {
            ChooseStoreOutcome.Done => await GetAsync(listId, cancellationToken).ConfigureAwait(false),
            ChooseStoreOutcome.StoreNotFound => OperationError.Of(StoreErrorCodes.NotFound, "There is no such store in this household."),
            _ => ListNotFound(),
        };
    }

    public async Task<OperationResult<ShoppingListSummaryServiceModel>> CreateListAsync(
        ShoppingListNameViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (GivenName.Tidy(input.Name, ShoppingListLimits.Name) is not { } name)
        {
            return ListNameInvalid();
        }

        var scope = household.Require();
        var now = clock.UtcNow;
        var list = new ShoppingList { Id = Guid.CreateVersion7(now), HouseholdId = scope.HouseholdId, Name = name, CreatedAt = now };

        return await lists.CreateAsync(list, cancellationToken).ConfigureAwait(false) switch
        {
            ListWriteOutcome.Done => new ShoppingListSummaryServiceModel(list.Id, list.Name, 0, 0),
            ListWriteOutcome.Full => OperationError.Of(
                ShoppingListErrorCodes.ListsFull,
                $"A household keeps at most {ShoppingListLimits.MaxLists} lists. Delete one first."),
            ListWriteOutcome.NameTaken => ListNameTaken(),
            _ => OperationError.Of(HouseholdErrorCodes.NotFound, "There is no such household, or you are not in it."),
        };
    }

    public async Task<OperationResult<ShoppingListSummaryServiceModel>> RenameListAsync(
        Guid listId, ShoppingListNameViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (GivenName.Tidy(input.Name, ShoppingListLimits.Name) is not { } name)
        {
            return ListNameInvalid();
        }

        switch (await lists.RenameAsync(household.Require().HouseholdId, listId, name, cancellationToken).ConfigureAwait(false))
        {
            case ListWriteOutcome.NameTaken:
                return ListNameTaken();
            case ListWriteOutcome.NotFound:
                return ListNotFound();
        }

        var all = await ListsAsync(cancellationToken).ConfigureAwait(false);
        return all.Value?.Lists.SingleOrDefault(summary => summary.Id == listId) is { } renamed ? renamed : ListNotFound();
    }

    public async Task<OperationResult> DeleteListAsync(Guid listId, CancellationToken cancellationToken) =>
        await lists.DeleteAsync(household.Require().HouseholdId, listId, cancellationToken).ConfigureAwait(false) switch
        {
            ListWriteOutcome.Done => OperationResult.Success,
            ListWriteOutcome.Last => OperationError.Of(
                ShoppingListErrorCodes.Last, "This is the household's only list, and one always stays. Rename it instead."),
            _ => ListNotFound(),
        };

    private static OperationError ListNameInvalid() => new(
        ShoppingListErrorCodes.Invalid,
        "Check what was sent.",
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["name"] = [$"Give the list a name of at most {ShoppingListLimits.Name} characters."],
        });

    private static OperationError ListNameTaken() => new(
        ShoppingListErrorCodes.NameTaken,
        "The household has a list by that name already.",
        new Dictionary<string, string[]>(StringComparer.Ordinal) { ["name"] = ["Choose a name no other list has."] });

    private static List<Guid>? Chosen(IReadOnlyList<Guid>? lineIds)
    {
        var chosen = (lineIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        return chosen.Count is > 0 and <= ShoppingListLimits.MaxLines ? chosen : null;
    }

    private static OperationError LinesInvalid() => new(
        ShoppingListErrorCodes.Invalid,
        "Check what was sent.",
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["lineIds"] = [$"Say which lines: at least one, and at most {ShoppingListLimits.MaxLines}."],
        });

    /// <summary>
    /// What the list keeps of one recipe line (PC-415). A name with an amount when Recipes gave both — "960 ml · Milk",
    /// leaving "warmed" and the like to the recipe, since a shop sells milk; otherwise the whole line, because its amount
    /// is in its words and a name alone would lose it.
    /// </summary>
    private static ShoppingListLine ToLine(
        RecipeLineForList line, RecipeForList recipe, Guid listId, HouseholdScope scope, DateTimeOffset at)
    {
        var name = line.IngredientName ?? line.Item;
        var named = line.Amount is not null && !string.IsNullOrWhiteSpace(name);
        var plain = named && line.PlainCount;

        return new ShoppingListLine
        {
            Id = Guid.CreateVersion7(at),
            HouseholdId = scope.HouseholdId,
            ListId = listId,
            Label = Cut(named ? name! : line.Shown, ShoppingListLimits.Label),
            Amount = named ? Cut(line.Amount!, ShoppingListLimits.Amount) : null,
            QuantityKind = named ? line.QuantityKind : null,
            Numerator = named ? line.Numerator : null,
            Denominator = named ? line.Denominator : null,
            HighNumerator = named ? line.HighNumerator : null,
            HighDenominator = named ? line.HighDenominator : null,
            Unit = named ? line.Unit : null,
            IngredientKey = line.IngredientKey,
            IngredientName = line.IngredientKey is null || string.IsNullOrWhiteSpace(name)
                ? null
                : Cut(name, ShoppingListLimits.IngredientName),
            PlainCount = plain && (line.CountWord is null || line.CountWord.Length <= ShoppingListLimits.CountWord),
            CountWord = plain && line.CountWord is { Length: <= ShoppingListLimits.CountWord } word ? word : null,
            RecipeId = recipe.RecipeId,
            RecipeLineId = line.LineId,
            RecipeTitle = Cut(recipe.Title, 200),
            RecipeSlug = Cut(recipe.Slug, 200),
            AddedAt = at,
            AddedByAccountId = scope.AccountId,
        };
    }

    private static string Cut(string words, int most) => words.Length <= most ? words : words[..most];

    /// <summary>
    /// The list as a cook reads it (RP.5.3), each item in its ingredient's aisle and the aisles in the order its store walks
    /// them (RP.5.4). An item the catalogue cannot place is in "other", which is never hidden.
    /// </summary>
    private async Task<ShoppingListServiceModel> ReadAsync(
        ShoppingList list, IReadOnlyList<ShoppingListLine> lines, CancellationToken cancellationToken)
    {
        // A store deleted a moment ago is no store: the list reads in Catalog's order.
        var store = list.StoreId is { } storeId ? await stores.FindAsync(storeId, cancellationToken).ConfigureAwait(false) : null;
        var order = AisleOrder.Of(await catalog.AislesAsync(cancellationToken).ConfigureAwait(false), store?.Order ?? []);
        var aisleOf = await catalog.AislesOfAsync(
            [.. lines.Select(line => line.IngredientKey).OfType<string>().Distinct(StringComparer.Ordinal)], cancellationToken)
            .ConfigureAwait(false);
        var place = order.Select((aisle, index) => (aisle.Key, index)).ToDictionary(pair => pair.Key, pair => pair.index, StringComparer.Ordinal);

        // What each of the household's people is called here, which every line says it was added by (PC-410, RP.5.7).
        var names = await lists.MemberNamesAsync(cancellationToken).ConfigureAwait(false);

        var items = ShoppingListMerge.Items(lines, names)
            .Select(item => item with
            {
                Aisle = AisleOrder.For(item.Key.StartsWith("i:", StringComparison.Ordinal) ? item.Key[2..] : null, aisleOf, order),
            })
            .OrderBy(item => place[item.Aisle])
            .ToList();
        var entries = items.SelectMany(item => item.Entries).ToList();
        var used = items.Select(item => item.Aisle).ToHashSet(StringComparer.Ordinal);

        return Read(
            list,
            lines,
            names,
            items,
            entries.Count(entry => !entry.Checked),
            entries.Count(entry => entry.Checked),
            store is { Store: var chosen } ? new ShoppingListStoreServiceModel(chosen.Id, chosen.Name) : null,
            [.. order.Where(aisle => used.Contains(aisle.Key))]);
    }

    private static ShoppingListServiceModel Read(
        ShoppingList list,
        IReadOnlyList<ShoppingListLine> lines,
        IReadOnlyDictionary<Guid, string> names,
        IReadOnlyList<ShoppingListItemServiceModel> items,
        int toBuy,
        int ticked,
        ShoppingListStoreServiceModel? store,
        IReadOnlyList<AisleServiceModel> aisles) => new(
        list.Id,
        list.Name,
        toBuy,
        ticked,
        ShoppingListLimits.MaxLines,
        [.. lines.Select(line => ToServiceModel(line, names))],
        [.. lines
            .Where(line => line.RecipeId is not null)
            .GroupBy(line => line.RecipeId!.Value)
            .Select(group => new ShoppingListRecipeServiceModel(
                group.Key, group.Last().RecipeTitle ?? string.Empty, group.Last().RecipeSlug ?? string.Empty, group.Count()))],
        items,
        store,
        aisles);

    private static ShoppingListLineServiceModel ToServiceModel(
        ShoppingListLine line, IReadOnlyDictionary<Guid, string>? names) => new(
        line.Id,
        line.Label,
        line.Amount,
        line.CheckedAt is not null,
        line.RecipeId is { } recipeId
            ? new ShoppingLineRecipeServiceModel(recipeId, line.RecipeTitle ?? string.Empty, line.RecipeSlug ?? string.Empty)
            : null,
        ShoppingListMerge.AddedBy(line, names));

    private static OperationError ListNotFound() =>
        OperationError.Of(ShoppingListErrorCodes.ListNotFound, "There is no such list in this household.");

    private static OperationError LineNotFound() =>
        OperationError.Of(ShoppingListErrorCodes.LineNotFound, "That is not on the list any more.");
}
