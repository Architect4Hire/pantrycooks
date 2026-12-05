using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Managers.Pictures;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// Recipes' EF queries and writes. A recipe is published content, so there is no global owner filter to lean on
/// (<see cref="RecipesDbContext"/>): a read either names a publication state, and returns only a published recipe
/// (<see cref="FindPublishedBySlugAsync"/>, <see cref="FindPublishedByIdAsync"/>), or is an editor's
/// (<see cref="FindForEditorAsync"/>, <see cref="ListForEditorAsync"/>) and sees a recipe in any state. There is no
/// third kind, and the public paths never call an editor's read.
/// </summary>
internal interface IRecipeRepository
{
    /// <summary>Which recipe a slug names, and whether it is the recipe's current one. Null for an unknown slug.</summary>
    Task<SlugOwner?> FindSlugAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// The published recipe a slug names, with its pictures. Null for a draft, a hidden or a retired one, so a
    /// visitor cannot tell one from a recipe that does not exist.
    /// </summary>
    Task<RecipeRecord?> FindPublishedBySlugAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// The same read by id, for the recipe a retired slug was renamed from: held to the same publication condition,
    /// so a redirect never reaches a recipe the slug read could not.
    /// </summary>
    Task<RecipeRecord?> FindPublishedByIdAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The recipe as an editor sees it, in any state. Null when there is no such recipe.</summary>
    Task<RecipeRecord?> FindForEditorAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The editors' list, by slug, from <paramref name="cursor"/> exclusive; one more than asked for.</summary>
    Task<List<RecipeSummaryRecord>> ListForEditorAsync(
        string? status, string? query, string? cursor, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the slug has ever been issued to a recipe other than <paramref name="exceptRecipeId"/>. A slug is
    /// never reused, so this covers retired slugs too.
    /// </summary>
    Task<bool> IsSlugTakenAsync(string slug, Guid? exceptRecipeId, CancellationToken cancellationToken);

    /// <summary>
    /// What each of <paramref name="assetIds"/> was uploaded for, as Media published it. An id the projection does
    /// not hold is absent from the answer, which is what tells "not ready" from "ready, but not a photograph".
    /// </summary>
    Task<Dictionary<Guid, string>> PurposesOfAsync(IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>Writes the recipe, its first slug and its gallery as a draft. The caller owns the transaction.</summary>
    Task AddAsync(Guid recipeId, RecipeContent content, string slug, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the recipe from the version the editor read. False, having written nothing, when the recipe has gone
    /// or has moved on; a slug different from the current one retires the old one and keeps it redirecting.
    /// </summary>
    Task<bool> SaveAsync(
        Guid recipeId, RecipeContent content, int version, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the publication Business decided: the state, the instant it first became public and the instant it
    /// last changed. False, having written nothing, when the recipe has gone or has moved on.
    /// </summary>
    Task<bool> MarkPublishedAsync(
        Guid recipeId, int version, DateTimeOffset publishedAt, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Writes Media's facts about one ready picture, renditions and all. Idempotent, and it ignores an event older
    /// than what the projection holds.
    /// </summary>
    Task ProjectPictureAsync(PictureUpdate update, CancellationToken cancellationToken);

    /// <summary>Whether this account's pictures have been erased, so nothing of theirs may be projected (PC-101).</summary>
    Task<bool> IsAccountErasedAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the account's tombstone, so every projection path refuses from now on. Committed before anything is
    /// deleted: a picture already in flight must find it rather than race the deletion (PC-101).
    /// </summary>
    Task TombstoneAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Every picture the projection holds for an account, so one pass can erase exactly those.</summary>
    Task<IReadOnlyList<Guid>> ListPictureIdsOfAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the named pictures off every recipe that showed them and deletes their projected rows. A recipe that
    /// loses a picture is touched, because what a page shows has changed.
    /// </summary>
    /// <returns>How many pictures went.</returns>
    Task<int> ErasePicturesAsync(
        IReadOnlyList<Guid> assetIds, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class RecipeRepository(RecipesDbContext context) : IRecipeRepository
{
    public async Task<SlugOwner?> FindSlugAsync(string slug, CancellationToken cancellationToken) =>
        await context.RecipeSlugs.AsNoTracking()
            .Where(row => row.Slug == slug)
            .Select(row => new SlugOwner(row.RecipeId, row.IsCurrent))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public Task<RecipeRecord?> FindPublishedBySlugAsync(string slug, CancellationToken cancellationToken) =>
        RecipeAsync(
            context.Recipes.AsNoTracking()
                .Where(recipe => recipe.Slug == slug && recipe.Status == RecipeStatuses.Published),
            cancellationToken);

    public Task<RecipeRecord?> FindPublishedByIdAsync(Guid recipeId, CancellationToken cancellationToken) =>
        RecipeAsync(
            context.Recipes.AsNoTracking()
                .Where(recipe => recipe.Id == recipeId && recipe.Status == RecipeStatuses.Published),
            cancellationToken);

    public Task<RecipeRecord?> FindForEditorAsync(Guid recipeId, CancellationToken cancellationToken) =>
        RecipeAsync(context.Recipes.AsNoTracking().Where(recipe => recipe.Id == recipeId), cancellationToken);

    public Task<List<RecipeSummaryRecord>> ListForEditorAsync(
        string? status, string? query, string? cursor, int take, CancellationToken cancellationToken)
    {
        var recipes = context.Recipes.AsNoTracking();

        if (status is not null)
        {
            recipes = recipes.Where(recipe => recipe.Status == status);
        }

        if (query is not null)
        {
            recipes = recipes.Where(recipe => recipe.Title.Contains(query) || recipe.Slug.Contains(query));
        }

        if (cursor is not null)
        {
            recipes = recipes.Where(recipe => recipe.Slug.CompareTo(cursor) > 0);
        }

        return recipes
            .OrderBy(recipe => recipe.Slug)
            .Take(take)
            .Select(recipe => new RecipeSummaryRecord(
                recipe.Id, recipe.Slug, recipe.Title, recipe.Status, recipe.HeroPictureAssetId != null, recipe.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsSlugTakenAsync(string slug, Guid? exceptRecipeId, CancellationToken cancellationToken) =>
        context.RecipeSlugs.AsNoTracking()
            .AnyAsync(row => row.Slug == slug && (exceptRecipeId == null || row.RecipeId != exceptRecipeId), cancellationToken);

    public async Task<Dictionary<Guid, string>> PurposesOfAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken)
    {
        if (assetIds.Count == 0)
        {
            return [];
        }

        var known = await context.RecipePictures.AsNoTracking()
            .Where(picture => assetIds.Contains(picture.AssetId))
            .Select(picture => new { picture.AssetId, picture.Purpose })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return known.ToDictionary(picture => picture.AssetId, picture => picture.Purpose);
    }

    public async Task AddAsync(
        Guid recipeId, RecipeContent content, string slug, DateTimeOffset now, CancellationToken cancellationToken)
    {
        context.Recipes.Add(new Recipe
        {
            Id = recipeId,
            Slug = slug,
            Title = content.Title,
            Summary = content.Summary,

            // A recipe is created as a draft, whoever created it: nothing is public until someone publishes it.
            Status = RecipeStatuses.Draft,
            HeroPictureAssetId = content.HeroPictureAssetId,
            CreatedAt = now,
            UpdatedAt = now,
        });

        context.RecipeSlugs.Add(new RecipeSlug
        {
            Slug = slug,
            RecipeId = recipeId,
            IsCurrent = true,
            CreatedAt = now,
        });

        AddGallery(recipeId, content.GalleryAssetIds, now);

        // Every group is new on a create, whatever the drafts say: Business has already refused an id, because
        // there is nothing yet for one to identify.
        AddGroups(context.RecipeIngredientGroups, recipeId, content.IngredientGroups, now);
        AddGroups(context.RecipeStepGroups, recipeId, content.StepGroups, now);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> SaveAsync(
        Guid recipeId, RecipeContent content, int version, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null || recipe.Version != version)
        {
            return false;
        }

        recipe.Title = content.Title;
        recipe.Summary = content.Summary;
        recipe.HeroPictureAssetId = content.HeroPictureAssetId;
        recipe.UpdatedAt = now;
        recipe.Version++;

        if (content.Slug is { } slug && !string.Equals(slug, recipe.Slug, StringComparison.Ordinal))
        {
            await RenameAsync(recipe, slug, now, cancellationToken).ConfigureAwait(false);
        }

        var gallery = await context.RecipeGalleryItems
            .Where(item => item.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Rewritten rather than merged: positions are contiguous from 1, and a reorder changes most of them anyway.
        context.RecipeGalleryItems.RemoveRange(gallery);
        AddGallery(recipeId, content.GalleryAssetIds, now);

        await ApplyGroupsAsync(
            context.RecipeIngredientGroups, recipeId, content.IngredientGroups, now, cancellationToken)
            .ConfigureAwait(false);

        await ApplyGroupsAsync(context.RecipeStepGroups, recipeId, content.StepGroups, now, cancellationToken)
            .ConfigureAwait(false);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> MarkPublishedAsync(
        Guid recipeId, int version, DateTimeOffset publishedAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null || recipe.Version != version)
        {
            return false;
        }

        // The values Business decided, written as they are: which state a recipe may be published from, and whether
        // this is the publication that settles its date, are product rules and are not decided here
        // (.claude/rules/backend.md, "Repository and Gateway").
        recipe.Status = RecipeStatuses.Published;
        recipe.PublishedAt = publishedAt;
        recipe.UpdatedAt = now;
        recipe.Version++;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task ProjectPictureAsync(PictureUpdate update, CancellationToken cancellationToken)
    {
        var picture = update.Picture;

        var existing = await context.RecipePictures
            .Include(row => row.Renditions)
            .SingleOrDefaultAsync(row => row.AssetId == picture.AssetId, cancellationToken).ConfigureAwait(false);

        // Older than what the projection holds, or the same delivery again: nothing to apply
        // (.claude/rules/messaging.md, "Consuming"; ProjectionGuard is that rule).
        if (!ProjectionGuard.IsNewer(existing?.ObservedAt, update.OccurredAt))
        {
            return;
        }

        if (existing is null)
        {
            existing = new RecipePicture { AssetId = picture.AssetId };
            context.RecipePictures.Add(existing);
        }
        else
        {
            context.RecipePictureRenditions.RemoveRange(existing.Renditions);
        }

        existing.AssetVersionId = picture.AssetVersionId;
        existing.OwnerAccountId = update.OwnerAccountId;
        existing.Purpose = picture.Purpose;
        existing.Width = picture.Width;
        existing.Height = picture.Height;
        existing.AltText = picture.AltText;
        existing.RightsHolder = picture.RightsHolder;
        existing.Attribution = picture.Attribution;
        existing.ReadyAt = picture.ReadyAt;
        existing.ObservedAt = update.OccurredAt;

        foreach (var rendition in picture.Renditions)
        {
            context.RecipePictureRenditions.Add(new RecipePictureRendition
            {
                Id = rendition.Id,
                AssetId = picture.AssetId,
                Format = rendition.Format,
                MediaType = rendition.MediaType,
                Width = rendition.Width,
                Height = rendition.Height,
                ByteSize = rendition.ByteSize,
            });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> IsAccountErasedAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.RecipeAccountErasures.AsNoTracking().AnyAsync(row => row.AccountId == accountId, cancellationToken);

    public async Task TombstoneAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.RecipeAccountErasures
            .AnyAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.RecipeAccountErasures.Add(new RecipeAccountErasure { AccountId = accountId, ErasedAt = now });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> ListPictureIdsOfAsync(Guid accountId, CancellationToken cancellationToken) =>
        await context.RecipePictures.AsNoTracking()
            .Where(picture => picture.OwnerAccountId == accountId)
            .Select(picture => picture.AssetId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> ErasePicturesAsync(
        IReadOnlyList<Guid> assetIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (assetIds.Count == 0)
        {
            return 0;
        }

        // The recipes that showed them first, so no recipe is left naming a picture this schema no longer holds.
        // Media has deleted the bytes, so the alternative is a page with a broken photograph and a credit for
        // somebody who asked to be forgotten.
        var showing = await context.Recipes
            .Where(recipe => recipe.HeroPictureAssetId != null && assetIds.Contains(recipe.HeroPictureAssetId.Value))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var recipe in showing)
        {
            recipe.HeroPictureAssetId = null;
            Touch(recipe, now);
        }

        var galleryItems = await context.RecipeGalleryItems
            .Where(item => assetIds.Contains(item.AssetId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (galleryItems.Count > 0)
        {
            context.RecipeGalleryItems.RemoveRange(galleryItems);

            var affected = await context.Recipes
                .Where(recipe => galleryItems.Select(item => item.RecipeId).Contains(recipe.Id))
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            foreach (var recipe in affected)
            {
                Touch(recipe, now);
            }
        }

        var renditions = await context.RecipePictureRenditions
            .Where(rendition => assetIds.Contains(rendition.AssetId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        context.RecipePictureRenditions.RemoveRange(renditions);

        var pictures = await context.RecipePictures
            .Where(picture => assetIds.Contains(picture.AssetId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        context.RecipePictures.RemoveRange(pictures);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return pictures.Count;
    }

    /// <summary>
    /// Records that what a recipe shows has changed. The version moves too: an editor holding the old one is told
    /// to read again, and sees that the picture has gone, rather than saving it back.
    /// </summary>
    private static void Touch(Recipe recipe, DateTimeOffset now)
    {
        recipe.UpdatedAt = now;
        recipe.Version++;
    }

    /// <summary>
    /// Persists the slug transition Business decided: retires the recipe's current slug and makes
    /// <paramref name="slug"/> the one it is read by. The retired row stays for good, so the old URL keeps leading
    /// to the recipe (RC-01).
    /// </summary>
    /// <remarks>
    /// Whether this slug may be taken at all is Business's question, asked and answered before the write
    /// (<c>IsSlugTakenAsync</c> with this recipe excepted): taken by another recipe, ever, it is refused; its own
    /// former slug, it comes back. All this does is move the rows to match.
    /// </remarks>
    private async Task RenameAsync(Recipe recipe, string slug, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var current = await context.RecipeSlugs
            .SingleOrDefaultAsync(row => row.RecipeId == recipe.Id && row.IsCurrent, cancellationToken).ConfigureAwait(false);

        if (current is not null)
        {
            current.IsCurrent = false;
            current.RetiredAt = now;
        }

        // The recipe may be taking back a slug it had before, which is the one case a slug is reused: by the recipe
        // that owned it. Then the row exists and becomes current again rather than being inserted twice.
        var taking = await context.RecipeSlugs
            .SingleOrDefaultAsync(row => row.Slug == slug, cancellationToken).ConfigureAwait(false);

        if (taking is null)
        {
            context.RecipeSlugs.Add(new RecipeSlug
            {
                Slug = slug,
                RecipeId = recipe.Id,
                IsCurrent = true,
                CreatedAt = now,
            });
        }
        else
        {
            taking.IsCurrent = true;
            taking.RetiredAt = null;
        }

        recipe.Slug = slug;
    }

    /// <summary>
    /// Writes the groups the drafts name, in the order they were given: one with an id keeps that row and
    /// everything hanging from it, one without is inserted, and one the recipe has that no draft names is deleted
    /// (RC-03). The caller owns the transaction and the save.
    /// </summary>
    /// <remarks>
    /// The gallery beside it is rewritten wholesale, because a gallery row holds nothing but a position. A group
    /// does: RP.1.4's steps and RP.1.8's ingredient lines hang from one, so a group's identity has to survive a
    /// rename and a reorder, and only the rows an editor really removed may go.
    /// </remarks>
    private async Task ApplyGroupsAsync<TGroup>(
        DbSet<TGroup> groups,
        Guid recipeId,
        IReadOnlyList<RecipeGroupDraft> drafts,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        where TGroup : RecipeGroup, new()
    {
        var existing = await groups
            .Where(group => group.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var kept = new HashSet<Guid>();
        var position = 1;

        foreach (var draft in drafts)
        {
            TGroup group;

            if (draft.Id is { } id)
            {
                // Business checked this id against the recipe's own groups, and the recipe's version has been held
                // since: the row is here, and if it is not, something wrote groups outside this seam.
                group = existing.Single(row => row.Id == id);
            }
            else
            {
                group = new TGroup { Id = Guid.CreateVersion7(now), RecipeId = recipeId, CreatedAt = now };
                groups.Add(group);
            }

            group.Name = draft.Name;
            group.Position = position++;
            kept.Add(group.Id);
        }

        groups.RemoveRange(existing.Where(group => !kept.Contains(group.Id)));
    }

    private static void AddGroups<TGroup>(
        DbSet<TGroup> groups, Guid recipeId, IReadOnlyList<RecipeGroupDraft> drafts, DateTimeOffset now)
        where TGroup : RecipeGroup, new()
    {
        var position = 1;

        foreach (var draft in drafts)
        {
            groups.Add(new TGroup
            {
                Id = Guid.CreateVersion7(now),
                RecipeId = recipeId,
                Name = draft.Name,
                Position = position++,
                CreatedAt = now,
            });
        }
    }

    private void AddGallery(Guid recipeId, IReadOnlyList<Guid> assetIds, DateTimeOffset now)
    {
        var position = 1;

        foreach (var assetId in assetIds)
        {
            context.RecipeGalleryItems.Add(new RecipeGalleryItem
            {
                Id = Guid.CreateVersion7(now),
                RecipeId = recipeId,
                AssetId = assetId,
                Position = position++,
                CreatedAt = now,
            });
        }
    }

    /// <summary>
    /// One recipe with its slugs, its gallery and the projected facts of every picture it shows. The <c>where</c>
    /// the caller supplied is what decides which recipes may be read, so there is exactly one shape of this query.
    /// </summary>
    private async Task<RecipeRecord?> RecipeAsync(IQueryable<Recipe> recipes, CancellationToken cancellationToken)
    {
        var recipe = await recipes.SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (recipe is null)
        {
            return null;
        }

        var retired = await context.RecipeSlugs.AsNoTracking()
            .Where(row => row.RecipeId == recipe.Id && !row.IsCurrent)
            .OrderByDescending(row => row.RetiredAt)
            .Select(row => row.Slug)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var gallery = await context.RecipeGalleryItems.AsNoTracking()
            .Where(item => item.RecipeId == recipe.Id)
            .OrderBy(item => item.Position)
            .Select(item => item.AssetId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Always by position, in both kinds and on every path: the order a recipe's groups are read in is the one
        // its editor put them in, and nothing else decides it (RC-03).
        var ingredientGroups = await GroupsAsync(
            context.RecipeIngredientGroups, recipe.Id, cancellationToken).ConfigureAwait(false);

        var stepGroups = await GroupsAsync(context.RecipeStepGroups, recipe.Id, cancellationToken)
            .ConfigureAwait(false);

        var wanted = gallery.ToList();
        if (recipe.HeroPictureAssetId is { } hero)
        {
            wanted.Add(hero);
        }

        var pictures = await PicturesAsync(wanted, cancellationToken).ConfigureAwait(false);

        return new RecipeRecord(
            recipe.Id,
            recipe.Slug,
            retired,
            recipe.Title,
            recipe.Summary,
            recipe.Status,
            recipe.Version,
            recipe.HeroPictureAssetId is { } id && pictures.TryGetValue(id, out var heroPicture) ? heroPicture : null,

            // A picture the projection has not caught up with yet is left out rather than returned half-drawn: the
            // page shows the recipe without it, and the next read has it (.claude/rules/services.md, "Consistency").
            [.. gallery.Select(assetId => pictures.TryGetValue(assetId, out var picture) ? picture : null).OfType<PictureRecord>()],
            ingredientGroups,
            stepGroups,
            recipe.CreatedAt,
            recipe.UpdatedAt,
            recipe.PublishedAt);
    }

    private static async Task<List<RecipeGroupRecord>> GroupsAsync<TGroup>(
        DbSet<TGroup> groups, Guid recipeId, CancellationToken cancellationToken)
        where TGroup : RecipeGroup =>
        await groups.AsNoTracking()
            .Where(group => group.RecipeId == recipeId)
            .OrderBy(group => group.Position)
            .Select(group => new RecipeGroupRecord(group.Id, group.Name))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    private async Task<Dictionary<Guid, PictureRecord>> PicturesAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken)
    {
        if (assetIds.Count == 0)
        {
            return [];
        }

        var pictures = await context.RecipePictures.AsNoTracking()
            .Where(picture => assetIds.Contains(picture.AssetId))
            .Select(picture => new PictureRecord(
                picture.AssetId,
                picture.Width,
                picture.Height,
                picture.AltText,
                picture.RightsHolder,
                picture.Attribution,
                context.RecipePictureRenditions.AsNoTracking()
                    .Where(rendition => rendition.AssetId == picture.AssetId)
                    .OrderBy(rendition => rendition.Width)
                    .Select(rendition => new RenditionRecord(
                        rendition.Id, rendition.Format, rendition.MediaType, rendition.Width, rendition.Height, rendition.ByteSize))
                    .ToList()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return pictures.ToDictionary(picture => picture.AssetId);
    }
}
