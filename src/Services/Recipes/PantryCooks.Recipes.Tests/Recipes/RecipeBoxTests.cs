using PantryCooks.BuildingBlocks.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// The recipe box (RP.1.19, BR-03): saving a recipe, shelving saves in folders, and the private note on each —
/// and that none of it is ever another account's.
/// </summary>
public class RecipeBoxTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    // ---- Saving --------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_published_recipe_goes_into_the_box_and_saving_it_again_is_the_same_save()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Dal", "dal");
        var cook = Signed(recipes);

        var saved = await recipes.Box(box => box.SaveAsync(new SaveRecipeToBoxViewModel(recipe.Id), None));
        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.True(saved.Value!.Created);
        Assert.Equal("Dal", saved.Value.Entry.Title);
        Assert.True(saved.Value.Entry.Available);
        Assert.Equal("dal", saved.Value.Entry.Slug);
        Assert.Null(saved.Value.Entry.FolderId);

        var again = await recipes.Box(box => box.SaveAsync(new SaveRecipeToBoxViewModel(recipe.Id), None));
        Assert.True(again.Succeeded, again.Error?.Code);
        Assert.False(again.Value!.Created);
        Assert.Equal(saved.Value.Entry.SavedAt, again.Value.Entry.SavedAt);

        Assert.Equal((1, 0), await recipes.BoxRowCountsAsync());
        Assert.Single((await Page(recipes)).Items, entry => entry.RecipeId == recipe.Id);
        Assert.Equal(cook, recipes.Caller.AccountId is { } id ? Guid.Parse(id) : Guid.Empty);
    }

    [Fact]
    public async Task A_recipe_nobody_may_read_cannot_be_saved()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var draft = await recipes.Editor(admin => admin.CreateAsync(new CreateRecipeViewModel("Draft", "draft"), None));
        Assert.True(draft.Succeeded, draft.Error?.Code);

        var hidden = await recipes.PublishedAsync("Hidden", "hidden");
        await recipes.ForceStatusAsync(hidden.Id, RecipeStatuses.Hidden);

        var retired = await recipes.PublishedAsync("Retired", "retired");
        await recipes.ForceStatusAsync(retired.Id, RecipeStatuses.Retired);

        var imported = await recipes.PublishedAsync("Imported", "imported");
        await recipes.ForceSourceAsync(imported.Id, RecipeSources.Imported);

        Signed(recipes);

        foreach (var recipeId in new[] { draft.Value!.Id, hidden.Id, retired.Id, imported.Id, Guid.CreateVersion7() })
        {
            var refused = await recipes.Box(box => box.SaveAsync(new SaveRecipeToBoxViewModel(recipeId), None));

            Assert.False(refused.Succeeded);
            Assert.Equal(RecipeErrorCodes.RecipeNotFound, refused.Error!.Code);
        }

        Assert.Equal((0, 0), await recipes.BoxRowCountsAsync());
    }

    [Fact]
    public async Task A_save_needs_a_recipe_id()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        Signed(recipes);

        var refused = await recipes.Box(box => box.SaveAsync(new SaveRecipeToBoxViewModel(), None));

        Assert.False(refused.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.RecipeBoxInvalid, refused.Error!.Code);
        Assert.Contains("recipeId", refused.Error.FieldErrors.Keys);
    }

    [Fact]
    public async Task Unsaving_takes_the_recipe_and_its_note_out_of_the_box()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Pie", "pie");
        Signed(recipes);
        await SaveAsync(recipes, recipe.Id);

        var note = await recipes.Box(box => box.WriteNoteAsync(recipe.Id, new WriteRecipeNoteViewModel(1, "Half the sugar."), None));
        Assert.True(note.Succeeded, note.Error?.Code);

        var removed = await recipes.Box(box => box.UnsaveAsync(recipe.Id, None));
        Assert.True(removed.Succeeded, removed.Error?.Code);
        Assert.Equal((0, 0), await recipes.BoxRowCountsAsync());

        // And again: a recipe that is not in the box answers the same as one that never was.
        var twice = await recipes.Box(box => box.UnsaveAsync(recipe.Id, None));
        Assert.False(twice.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.SaveNotFound, twice.Error!.Code);
    }

    [Fact]
    public async Task The_box_is_newest_first_and_pages_by_its_cursor()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var titles = new[] { "One", "Two", "Three", "Four", "Five" };
        var saved = new List<Guid>();

        foreach (var title in titles)
        {
            var recipe = await recipes.PublishedAsync(title, title.ToLowerInvariant());
            saved.Add(recipe.Id);
        }

        Signed(recipes);

        foreach (var recipeId in saved)
        {
            await SaveAsync(recipes, recipeId);
            recipes.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var first = await Page(recipes, limit: 2);
        Assert.Equal(["Five", "Four"], first.Items.Select(entry => entry.Title));
        Assert.NotNull(first.NextCursor);

        var second = await Page(recipes, limit: 2, cursor: first.NextCursor);
        Assert.Equal(["Three", "Two"], second.Items.Select(entry => entry.Title));

        var last = await Page(recipes, limit: 2, cursor: second.NextCursor);
        Assert.Equal(["One"], last.Items.Select(entry => entry.Title));
        Assert.Null(last.NextCursor);
    }

    [Fact]
    public async Task Two_recipes_saved_in_one_tick_page_without_losing_or_repeating_either()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var first = await recipes.PublishedAsync("First", "first");
        var second = await recipes.PublishedAsync("Second", "second");
        Signed(recipes);

        // The clock does not move, so both saves carry the same instant and the cursor's tie-break — the recipe —
        // is the only thing deciding the order. A predicate that disagreed with the order would drop one or answer
        // it twice.
        await SaveAsync(recipes, first.Id);
        await SaveAsync(recipes, second.Id);

        var one = await Page(recipes, limit: 1);
        Assert.Single(one.Items);
        Assert.NotNull(one.NextCursor);

        var two = await Page(recipes, limit: 1, cursor: one.NextCursor);
        Assert.Single(two.Items);
        Assert.Null(two.NextCursor);

        Assert.Equal(
            new[] { first.Id, second.Id }.OrderBy(id => id).ToList(),
            new[] { one.Items[0].RecipeId, two.Items[0].RecipeId }.OrderBy(id => id).ToList());
    }

    [Fact]
    public async Task Shelving_a_saved_recipe_leaves_its_note_writable_from_the_version_it_was_read_at()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Ragu", "ragu");
        Signed(recipes);

        var entry = await SaveAsync(recipes, recipe.Id);
        var folder = await FolderAsync(recipes, "Sunday");

        // A move is not a change to the note, so it does not spend the note's version (PC-219): a cook with the
        // note open who shelves the recipe can still save what they typed.
        var moved = await recipes.Box(box => box.MoveAsync(recipe.Id, new MoveRecipeBoxSaveViewModel(folder.Id), None));
        Assert.True(moved.Succeeded, moved.Error?.Code);

        var written = await recipes.Box(box => box.WriteNoteAsync(
            recipe.Id, new WriteRecipeNoteViewModel(entry.Version, "Six hours, not two."), None));

        Assert.True(written.Succeeded, written.Error?.Code);
        Assert.Equal("Six hours, not two.", written.Value!.Text);
        Assert.Equal(folder.Id, Assert.Single((await Page(recipes)).Items).FolderId);
    }

    [Fact]
    public async Task A_page_size_and_a_cursor_that_are_not_ones_are_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        Signed(recipes);

        foreach (var limit in new[] { 0, -1, RecipeBoxLimits.MaxPageSize + 1 })
        {
            var refused = await recipes.Box(box => box.ListAsync(null, null, limit, None));
            Assert.False(refused.Succeeded);
            Assert.Contains("limit", refused.Error!.FieldErrors.Keys);
        }

        var badCursor = await recipes.Box(box => box.ListAsync(null, "not-a-cursor", null, None));
        Assert.False(badCursor.Succeeded);
        Assert.Contains("cursor", badCursor.Error!.FieldErrors.Keys);

        var badFolder = await recipes.Box(box => box.ListAsync("shelf", null, null, None));
        Assert.False(badFolder.Succeeded);
        Assert.Contains("folder", badFolder.Error!.FieldErrors.Keys);
    }

    // ---- A recipe that is no longer available --------------------------------------------------------------

    [Fact]
    public async Task A_recipe_taken_down_stays_in_the_box_as_no_longer_available()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var assetId = await recipes.ReadyPictureAsync();
        var recipe = await recipes.PublishedAsync("Stew", "stew", heroPictureAssetId: assetId);
        Signed(recipes);

        var saved = await SaveAsync(recipes, recipe.Id);
        Assert.NotNull(saved.Picture);

        var note = await recipes.Box(box => box.WriteNoteAsync(
            recipe.Id, new WriteRecipeNoteViewModel(saved.Version, "Double the thyme."), None));
        Assert.True(note.Succeeded, note.Error?.Code);

        await recipes.ForceStatusAsync(recipe.Id, RecipeStatuses.Hidden);

        var entry = Assert.Single((await Page(recipes)).Items);
        Assert.False(entry.Available);
        Assert.Equal("Stew", entry.Title);
        Assert.Null(entry.Slug);
        Assert.Null(entry.Picture);
        Assert.Null(entry.TotalMinutes);
        Assert.False(entry.Tested);
        Assert.Equal("Double the thyme.", entry.Note);
    }

    [Fact]
    public async Task An_unavailable_entry_is_named_by_the_title_it_was_saved_under_not_the_one_it_has_now()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Winter stew", "winter-stew");
        var cook = Signed(recipes);
        await SaveAsync(recipes, recipe.Id);

        // The editors retitle it and then take it down. The box never reads a title off a recipe its owner may not
        // read, so the entry keeps the name the cook saved.
        recipes.Caller.SignedIn(recipes.EditorAccountId, PlatformRoleNames.Editor);
        var renamed = await recipes.Editor(admin => admin.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, "Something else entirely", null, recipe.Summary),
            None));
        Assert.True(renamed.Succeeded, renamed.Error?.Code);
        await recipes.ForceStatusAsync(recipe.Id, RecipeStatuses.Retired);

        Signed(recipes, cook);
        Assert.Equal("Winter stew", Assert.Single((await Page(recipes)).Items).Title);
    }

    // ---- The note ------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_note_is_written_read_and_cleared_and_a_stale_write_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Cake", "cake");
        Signed(recipes);
        var entry = await SaveAsync(recipes, recipe.Id);

        var empty = await recipes.Box(box => box.GetNoteAsync(recipe.Id, None));
        Assert.True(empty.Succeeded, empty.Error?.Code);
        Assert.Null(empty.Value!.Text);

        var written = await recipes.Box(box => box.WriteNoteAsync(
            recipe.Id, new WriteRecipeNoteViewModel(entry.Version, "  Bake it five minutes longer.  "), None));
        Assert.True(written.Succeeded, written.Error?.Code);
        Assert.Equal("Bake it five minutes longer.", written.Value!.Text);
        Assert.NotEqual(entry.Version, written.Value.Version);

        // The version the first write moved on is the one the next must name.
        var stale = await recipes.Box(box => box.WriteNoteAsync(
            recipe.Id, new WriteRecipeNoteViewModel(entry.Version, "Something else."), None));
        Assert.False(stale.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.NoteStale, stale.Error!.Code);
        Assert.Equal("Bake it five minutes longer.", (await recipes.Box(box => box.GetNoteAsync(recipe.Id, None))).Value!.Text);

        var cleared = await recipes.Box(box => box.WriteNoteAsync(
            recipe.Id, new WriteRecipeNoteViewModel(written.Value.Version, "   "), None));
        Assert.True(cleared.Succeeded, cleared.Error?.Code);
        Assert.Null(cleared.Value!.Text);

        // Clearing the note keeps the save.
        Assert.Equal((1, 0), await recipes.BoxRowCountsAsync());
    }

    [Fact]
    public async Task A_note_longer_than_a_note_may_be_is_refused_and_one_on_an_unsaved_recipe_is_not_found()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Soup", "soup");
        Signed(recipes);
        var entry = await SaveAsync(recipes, recipe.Id);

        var tooLong = await recipes.Box(box => box.WriteNoteAsync(
            recipe.Id, new WriteRecipeNoteViewModel(entry.Version, new string('x', RecipeBoxLimits.Note + 1)), None));
        Assert.False(tooLong.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.RecipeBoxInvalid, tooLong.Error!.Code);
        Assert.Contains("text", tooLong.Error.FieldErrors.Keys);

        var unsaved = await recipes.Box(box => box.WriteNoteAsync(
            Guid.CreateVersion7(), new WriteRecipeNoteViewModel(1, "A note."), None));
        Assert.False(unsaved.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.SaveNotFound, unsaved.Error!.Code);
    }

    // ---- Folders -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Folders_are_made_renamed_and_counted_and_one_name_is_not_taken_twice()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Risotto", "risotto");
        Signed(recipes);

        var folder = await FolderAsync(recipes, "Weeknights");
        Assert.Equal("Weeknights", folder.Name);
        Assert.Equal(0, folder.Count);

        var taken = await recipes.Box(box => box.CreateFolderAsync(new CreateRecipeBoxFolderViewModel("weeknights"), None));
        Assert.False(taken.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.FolderNameTaken, taken.Error!.Code);

        await SaveAsync(recipes, recipe.Id, folder.Id);

        var renamed = await recipes.Box(box => box.RenameFolderAsync(
            folder.Id, new RenameRecipeBoxFolderViewModel(folder.Version, "School nights"), None));
        Assert.True(renamed.Succeeded, renamed.Error?.Code);
        Assert.Equal("School nights", renamed.Value!.Name);
        Assert.Equal(1, renamed.Value.Count);

        var stale = await recipes.Box(box => box.RenameFolderAsync(
            folder.Id, new RenameRecipeBoxFolderViewModel(folder.Version, "Anything"), None));
        Assert.False(stale.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.FolderStale, stale.Error!.Code);

        var blank = await recipes.Box(box => box.CreateFolderAsync(new CreateRecipeBoxFolderViewModel("   "), None));
        Assert.False(blank.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.FolderInvalid, blank.Error!.Code);

        var tooLong = await recipes.Box(box => box.CreateFolderAsync(
            new CreateRecipeBoxFolderViewModel(new string('x', RecipeBoxLimits.FolderName + 1)), None));
        Assert.False(tooLong.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.FolderInvalid, tooLong.Error!.Code);

        var listed = await recipes.Box(box => box.ListFoldersAsync(None));
        Assert.True(listed.Succeeded, listed.Error?.Code);
        Assert.Equal(["School nights"], listed.Value!.Folders.Select(shelf => shelf.Name));
        Assert.Equal(0, listed.Value.UnsortedCount);
        Assert.Equal(1, listed.Value.SavedCount);
    }

    [Fact]
    public async Task Deleting_a_folder_keeps_every_recipe_on_it_and_makes_them_unsorted()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Tagine", "tagine");
        Signed(recipes);

        var folder = await FolderAsync(recipes, "Sunday");
        var entry = await SaveAsync(recipes, recipe.Id, folder.Id);
        Assert.Equal(folder.Id, entry.FolderId);
        Assert.Equal("Sunday", entry.FolderName);

        var deleted = await recipes.Box(box => box.DeleteFolderAsync(folder.Id, None));
        Assert.True(deleted.Succeeded, deleted.Error?.Code);

        var kept = Assert.Single((await Page(recipes)).Items);
        Assert.Equal(recipe.Id, kept.RecipeId);
        Assert.Null(kept.FolderId);
        Assert.Null(kept.FolderName);

        var folders = await recipes.Box(box => box.ListFoldersAsync(None));
        Assert.Empty(folders.Value!.Folders);
        Assert.Equal(1, folders.Value.UnsortedCount);
    }

    [Fact]
    public async Task A_save_is_moved_onto_a_folder_and_off_it_and_a_folder_narrows_the_box()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var shelved = await recipes.PublishedAsync("Chilli", "chilli");
        var loose = await recipes.PublishedAsync("Pasta", "pasta");
        Signed(recipes);

        var folder = await FolderAsync(recipes, "Winter");
        await SaveAsync(recipes, shelved.Id);
        await SaveAsync(recipes, loose.Id);

        var moved = await recipes.Box(box => box.MoveAsync(shelved.Id, new MoveRecipeBoxSaveViewModel(folder.Id), None));
        Assert.True(moved.Succeeded, moved.Error?.Code);
        Assert.Equal(folder.Id, moved.Value!.FolderId);

        Assert.Equal([shelved.Id], (await Page(recipes, folder: folder.Id.ToString())).Items.Select(entry => entry.RecipeId));
        Assert.Equal([loose.Id], (await Page(recipes, folder: "unsorted")).Items.Select(entry => entry.RecipeId));
        Assert.Equal(2, (await Page(recipes)).Items.Count);

        var off = await recipes.Box(box => box.MoveAsync(shelved.Id, new MoveRecipeBoxSaveViewModel(null), None));
        Assert.True(off.Succeeded, off.Error?.Code);
        Assert.Null(off.Value!.FolderId);
        Assert.Equal(2, (await Page(recipes, folder: "unsorted")).Items.Count);
    }

    [Fact]
    public async Task A_folder_that_is_not_this_accounts_is_a_folder_that_does_not_exist()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Laksa", "laksa");

        var theirs = await recipes.BoxAs(Guid.CreateVersion7(), box =>
            box.CreateFolderAsync(new CreateRecipeBoxFolderViewModel("Theirs"), None));
        Assert.True(theirs.Succeeded, theirs.Error?.Code);

        Signed(recipes);

        var saving = await recipes.Box(box => box.SaveAsync(
            new SaveRecipeToBoxViewModel(recipe.Id, theirs.Value!.Id), None));
        Assert.False(saving.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.FolderNotFound, saving.Error!.Code);

        await SaveAsync(recipes, recipe.Id);

        var moving = await recipes.Box(box => box.MoveAsync(
            recipe.Id, new MoveRecipeBoxSaveViewModel(theirs.Value.Id), None));
        Assert.False(moving.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.FolderNotFound, moving.Error!.Code);

        var renaming = await recipes.Box(box => box.RenameFolderAsync(
            theirs.Value.Id, new RenameRecipeBoxFolderViewModel(1, "Mine now"), None));
        Assert.False(renaming.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.FolderNotFound, renaming.Error!.Code);

        var deleting = await recipes.Box(box => box.DeleteFolderAsync(theirs.Value.Id, None));
        Assert.False(deleting.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.FolderNotFound, deleting.Error!.Code);

        Assert.Equal((1, 1), await recipes.BoxRowCountsAsync());
    }

    // ---- Two accounts --------------------------------------------------------------------------------------

    [Fact]
    public async Task One_accounts_box_is_never_another_accounts()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var mine = await recipes.PublishedAsync("Mine", "mine");
        var theirs = await recipes.PublishedAsync("Theirs", "theirs");

        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        recipes.Caller.SignedIn(a);
        var folderA = await FolderAsync(recipes, "A's shelf");
        await SaveAsync(recipes, mine.Id, folderA.Id);
        var entryA = await recipes.Box(box => box.GetNoteAsync(mine.Id, None));
        await recipes.Box(box => box.WriteNoteAsync(mine.Id, new WriteRecipeNoteViewModel(entryA.Value!.Version, "A's note."), None));

        recipes.Caller.SignedIn(b);
        await SaveAsync(recipes, theirs.Id);

        // B's box holds B's one save, and nothing of A's — not the entry, not the folder, not the note.
        var bPage = await Page(recipes);
        Assert.Equal([theirs.Id], bPage.Items.Select(entry => entry.RecipeId));
        Assert.Empty((await recipes.Box(box => box.ListFoldersAsync(None))).Value!.Folders);

        var bReadsA = await recipes.Box(box => box.GetNoteAsync(mine.Id, None));
        Assert.False(bReadsA.Succeeded);
        Assert.Equal(RecipeBoxErrorCodes.SaveNotFound, bReadsA.Error!.Code);

        var bWritesA = await recipes.Box(box => box.WriteNoteAsync(mine.Id, new WriteRecipeNoteViewModel(1, "B was here."), None));
        Assert.False(bWritesA.Succeeded);

        var bMovesA = await recipes.Box(box => box.MoveAsync(mine.Id, new MoveRecipeBoxSaveViewModel(null), None));
        Assert.False(bMovesA.Succeeded);

        var bUnsavesA = await recipes.Box(box => box.UnsaveAsync(mine.Id, None));
        Assert.False(bUnsavesA.Succeeded);

        var bAsksAboutA = await recipes.Box(box => box.StatesAsync($"{mine.Id},{theirs.Id}", None));
        Assert.True(bAsksAboutA.Succeeded, bAsksAboutA.Error?.Code);
        Assert.Equal([theirs.Id], bAsksAboutA.Value!.Items.Select(state => state.RecipeId));

        // And A's box is exactly as it was.
        recipes.Caller.SignedIn(a);
        var aPage = await Page(recipes);
        Assert.Equal([mine.Id], aPage.Items.Select(entry => entry.RecipeId));
        Assert.Equal("A's note.", Assert.Single(aPage.Items).Note);
        Assert.Equal("A's shelf", Assert.Single(aPage.Items).FolderName);
        Assert.Equal((2, 1), await recipes.BoxRowCountsAsync());
    }

    [Fact]
    public async Task Two_accounts_may_each_have_a_folder_of_the_same_name()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var first = await recipes.BoxAs(Guid.CreateVersion7(), box =>
            box.CreateFolderAsync(new CreateRecipeBoxFolderViewModel("Weeknights"), None));
        var second = await recipes.BoxAs(Guid.CreateVersion7(), box =>
            box.CreateFolderAsync(new CreateRecipeBoxFolderViewModel("Weeknights"), None));

        Assert.True(first.Succeeded, first.Error?.Code);
        Assert.True(second.Succeeded, second.Error?.Code);
        Assert.NotEqual(first.Value!.Id, second.Value!.Id);
    }

    [Fact]
    public async Task A_caller_who_is_not_a_signed_in_person_has_no_box()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Open", "open");

        Signed(recipes);
        await SaveAsync(recipes, recipe.Id);

        foreach (var caller in new Action[] { recipes.Caller.Anonymous, () => recipes.Caller.Service("search") })
        {
            caller();

            var listed = await recipes.Box(box => box.ListAsync(null, null, null, None));
            Assert.False(listed.Succeeded);
            Assert.Equal(RecipeBoxErrorCodes.SaveNotFound, listed.Error!.Code);

            var saving = await recipes.Box(box => box.SaveAsync(new SaveRecipeToBoxViewModel(recipe.Id), None));
            Assert.False(saving.Succeeded);
        }

        Assert.Equal((1, 0), await recipes.BoxRowCountsAsync());
    }

    [Fact]
    public async Task The_context_refuses_to_write_a_row_for_another_account()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var mine = Signed(recipes);

        // What a layer that took an account id from anywhere but the session would do. The query filter guards
        // reads; this is the write side of the same rule (PC-45).
        await Assert.ThrowsAsync<InvalidOperationException>(() => recipes.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<RecipesDbContext>();
            context.Add(new RecipeBoxFolder
            {
                Id = Guid.CreateVersion7(),
                AccountId = Guid.CreateVersion7(),
                Name = "Someone else's",
                NormalizedName = "someone else's",
                CreatedAt = recipes.Host.Clock.UtcNow,
                UpdatedAt = recipes.Host.Clock.UtcNow,
                Version = 1,
            });

            await context.SaveChangesAsync();
        }));

        Assert.Equal(mine, Guid.Parse(recipes.Caller.AccountId!));
        Assert.Equal((0, 0), await recipes.BoxRowCountsAsync());
    }

    // ---- The cards' state read -----------------------------------------------------------------------------

    [Fact]
    public async Task One_read_answers_which_of_a_pages_recipes_are_saved()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var saved = await recipes.PublishedAsync("Saved", "saved");
        var notSaved = await recipes.PublishedAsync("Not saved", "not-saved");
        Signed(recipes);

        var entry = await SaveAsync(recipes, saved.Id);
        await recipes.Box(box => box.WriteNoteAsync(saved.Id, new WriteRecipeNoteViewModel(entry.Version, "Mine."), None));

        var states = await recipes.Box(box => box.StatesAsync($"{saved.Id}, {notSaved.Id}", None));

        Assert.True(states.Succeeded, states.Error?.Code);
        var state = Assert.Single(states.Value!.Items);
        Assert.Equal(saved.Id, state.RecipeId);
        Assert.True(state.HasNote);
        Assert.Null(state.FolderId);
    }

    [Fact]
    public async Task The_state_read_asks_about_recipes_and_no_more_than_a_page_of_them()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        Signed(recipes);

        foreach (var asked in new[] { null, "", "   ", "not-an-id", "," })
        {
            var refused = await recipes.Box(box => box.StatesAsync(asked, None));
            Assert.False(refused.Succeeded);
            Assert.Contains("recipes", refused.Error!.FieldErrors.Keys);
        }

        var tooMany = string.Join(',', Enumerable.Range(0, RecipeBoxLimits.MaxStateRecipes + 1).Select(_ => Guid.CreateVersion7()));
        var refusedMany = await recipes.Box(box => box.StatesAsync(tooMany, None));
        Assert.False(refusedMany.Succeeded);
        Assert.Contains("recipes", refusedMany.Error!.FieldErrors.Keys);
    }

    // ---- Account deletion ----------------------------------------------------------------------------------

    [Fact]
    public async Task An_accounts_deletion_takes_its_whole_box_and_leaves_every_other_accounts()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Kept", "kept");

        var going = Guid.CreateVersion7();
        var staying = Guid.CreateVersion7();

        recipes.Caller.SignedIn(going);
        var folder = await FolderAsync(recipes, "Theirs");
        var entry = await SaveAsync(recipes, recipe.Id, folder.Id);
        await recipes.Box(box => box.WriteNoteAsync(recipe.Id, new WriteRecipeNoteViewModel(entry.Version, "A note."), None));

        recipes.Caller.SignedIn(staying);
        await FolderAsync(recipes, "Mine");
        await SaveAsync(recipes, recipe.Id);

        Assert.Equal((2, 2), await recipes.BoxRowCountsAsync());

        // As Recipes' handler for Identity's AccountDeletionRequested runs it: as the service, with no account of
        // its own, which is why the erasure steps around the query filter.
        recipes.Caller.Service("identity");
        await recipes.EraseAsync(going);

        Assert.Equal((1, 1), await recipes.BoxRowCountsAsync());

        recipes.Caller.SignedIn(staying);
        Assert.Equal([recipe.Id], (await Page(recipes)).Items.Select(kept => kept.RecipeId));
        Assert.Equal(["Mine"], (await recipes.Box(box => box.ListFoldersAsync(None))).Value!.Folders.Select(shelf => shelf.Name));

        // And Identity is still told Recipes has finished.
        var answer = await recipes.PublishedErasureAnswerAsync(going.ToString());
        Assert.Equal(going.ToString(), answer.AccountId);
    }

    // ---- The cursor as SQL Server runs it ------------------------------------------------------------------

    [Fact]
    public void The_boxs_keyset_is_SQL_Server_SQL_and_its_tie_break_is_the_order_bys_own_comparison()
    {
        // SQLite proves the predicate and the order agree with each other; this proves the predicate reaches the
        // database at all on the provider that ships. A `Guid.CompareTo` EF could not translate would be evaluated
        // in memory — correct on a page, and a table scan on a box of thousands.
        var builder = new DbContextOptionsBuilder<RecipesDbContext>();
        builder.UseServiceSqlServer("Server=cursor-check;Database=none", RecipesDbContext.SchemaName);

        // With a caller, so the owner's query filter is a real comparison and not the `WHERE 0 = 1` a context with
        // no session collapses to — which would hide the keyset clause this test is about.
        var caller = new TestCaller();
        caller.SignedIn(Guid.CreateVersion7());

        using var context = new RecipesDbContext(builder.Options, caller);
        var at = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var after = Guid.CreateVersion7();

        var sql = context.RecipeBoxSaves.AsNoTracking()
            .Where(save => save.SavedAt < at || (save.SavedAt == at && save.RecipeId.CompareTo(after) < 0))
            .OrderByDescending(save => save.SavedAt)
            .ThenByDescending(save => save.RecipeId)
            .ToQueryString();

        Assert.Contains("[recipes].[RecipeBoxSaves]", sql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY [r].[SavedAt] DESC, [r].[RecipeId] DESC", sql, StringComparison.Ordinal);

        // The tie-break is a comparison in the WHERE clause on the same column the ORDER BY sorts by, so the two
        // cannot disagree whatever order SQL Server puts uniqueidentifiers in — and nothing is left to the client.
        Assert.Contains("[r].[RecipeId] <", sql, StringComparison.Ordinal);
        Assert.Contains("[r].[AccountId] =", sql, StringComparison.Ordinal);
    }

    // ---- Helpers -------------------------------------------------------------------------------------------

    /// <summary>Signs in as a cook with no platform role — the only caller the box answers.</summary>
    private static Guid Signed(RecipesHost recipes, Guid? accountId = null)
    {
        var account = accountId ?? Guid.CreateVersion7();
        recipes.Caller.SignedIn(account);
        return account;
    }

    private static async Task<RecipeBoxEntryServiceModel> SaveAsync(
        RecipesHost recipes, Guid recipeId, Guid? folderId = null)
    {
        var saved = await recipes.Box(box => box.SaveAsync(new SaveRecipeToBoxViewModel(recipeId, folderId), None));
        Assert.True(saved.Succeeded, saved.Error?.Code);
        return saved.Value!.Entry;
    }

    private static async Task<RecipeBoxFolderServiceModel> FolderAsync(RecipesHost recipes, string name)
    {
        var folder = await recipes.Box(box => box.CreateFolderAsync(new CreateRecipeBoxFolderViewModel(name), None));
        Assert.True(folder.Succeeded, folder.Error?.Code);
        return folder.Value!;
    }

    private static async Task<RecipeBoxPageServiceModel> Page(
        RecipesHost recipes, string? folder = null, string? cursor = null, int? limit = null)
    {
        var page = await recipes.Box(box => box.ListAsync(folder, cursor, limit, None));
        Assert.True(page.Succeeded, page.Error?.Code);
        return page.Value!;
    }
}
