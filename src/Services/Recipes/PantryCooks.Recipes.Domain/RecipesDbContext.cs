using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Pictures;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain;

/// <summary>
/// The Recipes service's context, in the <c>recipes</c> schema (RP.1.2–RP.1.6): recipes, every slug each has ever
/// had, the ordered gallery of pictures on each, the groups its ingredients and its method are divided into, the
/// ingredient lines and the ordered steps inside those groups with the references between them, the taxonomy terms
/// each is described by, the projection of Media's ready pictures the recipe page is rendered from, and the
/// projection of Catalog's managed taxonomy those terms are checked against, and each account's own recipe box
/// (RP.1.19) — beside the outbox, inbox, idempotency and analytics tables every service has.
/// </summary>
/// <remarks>
/// <para>
/// A published recipe is public content with an author (<c>.claude/rules/tenancy.md</c>, "Data zones"), so there is
/// no owner key and no global query filter: the public read is what an anonymous visitor's recipe page is served.
/// What stands in for a filter is that <c>RecipeRepository</c> has exactly two shapes of read — one an editor's,
/// which sees a recipe in any state, and one anyone's, which returns only what is published. The author arrives in
/// RP.1.7 (RC-10), with the column and the authorization that go with it.
/// </para>
/// <para>
/// No byte of a picture is in here, and there is no URL column: a recipe names a Media asset by its id, and the
/// facts needed to draw it come from Media's <c>MediaReady</c> event into
/// <see cref="Managers.Pictures.RecipePicture"/>. That is what makes "images go through the photo pipeline only"
/// a property of the schema rather than a rule someone has to remember.
/// </para>
/// <para>
/// The recipe box (RP.1.19, BR-03) is the one zone here that is <see cref="IAccountOwned"/>: a save and a folder are
/// one account's own, so both carry a global query filter on the session's account and a read with no session, or
/// for another account, finds nothing. Everything else in this schema is published content or platform reference
/// data, which is why the context took no caller until now. <c>IdentityDbContext</c> is the pattern this follows
/// (<c>rp-0-7-preferences.md</c>, PC-45), including the guard on writes.
/// </para>
/// <para>
/// That projection is the one account data this schema holds — an account's own words about its own photograph —
/// so Recipes is a participant in an account's deletion (PC-101): it erases those rows, takes the pictures off the
/// recipes that showed them, and publishes <c>Recipes.AccountDataErased</c>.
/// </para>
/// <para>
/// Every table it maps is listed in <see cref="Managers.DataRights.RecipesAccountData.Tables"/> with what an
/// account's deletion does to it (RP.0.8); the guard tests fail on a table that is not.
/// </para>
/// </remarks>
public sealed class RecipesDbContext : ServiceDbContext
{
    public const string SchemaName = "recipes";

    private readonly ICurrentCaller? caller;

    /// <summary>For the MigrationService and design time, where there is no caller and no owned row is read.</summary>
    public RecipesDbContext(DbContextOptions<RecipesDbContext> options)
        : base(options)
    {
    }

    /// <summary>For a request or a handler: the recipe box's rows are filtered to the caller's account.</summary>
    public RecipesDbContext(DbContextOptions<RecipesDbContext> options, ICurrentCaller caller)
        : base(options)
    {
        this.caller = caller;
    }

    public override string Schema => SchemaName;

    /// <summary>
    /// The account the box's rows are filtered to: the session's, or none. Read by the query filter on every query,
    /// so a context follows its caller.
    /// </summary>
    private Guid? OwnerAccountId => Guid.TryParse(caller?.AccountId, out var accountId) ? accountId : null;

    internal DbSet<Recipe> Recipes => Set<Recipe>();

    /// <summary>Every slug a recipe has ever had: the current one, and the retired ones that redirect to it.</summary>
    internal DbSet<RecipeSlug> RecipeSlugs => Set<RecipeSlug>();

    internal DbSet<RecipeGalleryItem> RecipeGalleryItems => Set<RecipeGalleryItem>();

    /// <summary>The named parts a recipe's ingredients are divided into, in order (RC-03).</summary>
    internal DbSet<RecipeIngredientGroup> RecipeIngredientGroups => Set<RecipeIngredientGroup>();

    /// <summary>The named parts its method is divided into, in order.</summary>
    internal DbSet<RecipeStepGroup> RecipeStepGroups => Set<RecipeStepGroup>();

    /// <summary>The ingredient lines inside those groups, as their author typed them (RP.1.4, RC-02's row).</summary>
    internal DbSet<RecipeIngredientLine> RecipeIngredientLines => Set<RecipeIngredientLine>();

    /// <summary>The steps inside the step groups, with their photographs and timers (RC-04).</summary>
    internal DbSet<RecipeStep> RecipeSteps => Set<RecipeStep>();

    /// <summary>Which ingredient lines each step uses (RC-04).</summary>
    internal DbSet<RecipeStepIngredientLine> RecipeStepIngredientLines => Set<RecipeStepIngredientLine>();

    /// <summary>Media's published facts about one ready picture, as a projection (RP.1.2).</summary>
    internal DbSet<RecipePicture> RecipePictures => Set<RecipePicture>();

    internal DbSet<RecipePictureRendition> RecipePictureRenditions => Set<RecipePictureRendition>();

    /// <summary>The managed taxonomy terms each recipe is described by, in its editor's order (RC-06).</summary>
    internal DbSet<RecipeTaxonomyTerm> RecipeTaxonomyTerms => Set<RecipeTaxonomyTerm>();

    /// <summary>Catalog's published taxonomy terms, as a projection (RP.1.6).</summary>
    internal DbSet<TaxonomyTerm> TaxonomyTerms => Set<TaxonomyTerm>();

    internal DbSet<TaxonomyTermName> TaxonomyTermNames => Set<TaxonomyTermName>();

    /// <summary>Catalog's published canonical ingredients, as a projection (RP.1.8): what a line's words are matched against.</summary>
    internal DbSet<CatalogIngredient> Ingredients => Set<CatalogIngredient>();

    internal DbSet<CatalogIngredientName> IngredientNames => Set<CatalogIngredientName>();

    internal DbSet<CatalogIngredientWord> IngredientWords => Set<CatalogIngredientWord>();

    internal DbSet<CatalogIngredientAllergen> IngredientAllergens => Set<CatalogIngredientAllergen>();

    internal DbSet<CatalogIngredientDiet> IngredientDiets => Set<CatalogIngredientDiet>();

    /// <summary>Moderators' overrides of a recipe's diet and allergen tags (RP.1.9).</summary>
    internal DbSet<RecipeTagOverride> RecipeTagOverrides => Set<RecipeTagOverride>();


    /// <summary>The ingredients whose changed Catalog answers the published recipes must say again (RP.1.16, PC-197).</summary>
    internal DbSet<RecipeTagRefresh> RecipeTagRefreshes => Set<RecipeTagRefresh>();

    /// <summary>Which accounts have been erased, so nothing of theirs is projected after the fact (PC-101).</summary>
    internal DbSet<RecipeAccountErasure> RecipeAccountErasures => Set<RecipeAccountErasure>();

    /// <summary>One account's shelves in its recipe box (RP.1.19). Account-owned, and filtered.</summary>
    internal DbSet<RecipeBoxFolder> RecipeBoxFolders => Set<RecipeBoxFolder>();

    /// <summary>The recipes one account has saved, with the private note on each (RP.1.19). Filtered likewise.</summary>
    internal DbSet<RecipeBoxSave> RecipeBoxSaves => Set<RecipeBoxSave>();

    /// <summary>Every time an account sent a recipe for moderation (RP.3.5, CM-01). Filtered likewise.</summary>
    internal DbSet<RecipeSubmission> RecipeSubmissions => Set<RecipeSubmission>();

    /// <summary>
    /// What a model proposed about a draft, waiting for its author (RP.3.6). The recipe's, not an account's: it
    /// carries no owner key and is written by a consumer acting as the service, which an owned row's write guard
    /// would refuse (PC-45).
    /// </summary>
    internal DbSet<RecipeAssistProposal> RecipeAssistProposals => Set<RecipeAssistProposal>();

    internal DbSet<RecipeAssistTagProposal> RecipeAssistTagProposals => Set<RecipeAssistTagProposal>();

    internal DbSet<RecipeAssistLineProposal> RecipeAssistLineProposals => Set<RecipeAssistLineProposal>();

    internal DbSet<RecipeAssistNutritionLine> RecipeAssistNutritionLines => Set<RecipeAssistNutritionLine>();

    /// <summary>Every time an account asked for help with a draft (RP.3.6). Account-owned, and filtered.</summary>
    internal DbSet<RecipeAssistRequest> RecipeAssistRequests => Set<RecipeAssistRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new RecipeConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeSlugConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeGalleryItemConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeIngredientGroupConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeStepGroupConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeIngredientLineConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeStepConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeStepIngredientLineConfiguration());
        modelBuilder.ApplyConfiguration(new RecipePictureConfiguration());
        modelBuilder.ApplyConfiguration(new RecipePictureRenditionConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeAccountErasureConfiguration());
        modelBuilder.ApplyConfiguration(new TaxonomyTermConfiguration());
        modelBuilder.ApplyConfiguration(new TaxonomyTermNameConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeTaxonomyTermConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogIngredientConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogIngredientNameConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogIngredientWordConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogIngredientAllergenConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogIngredientDietConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeTagOverrideConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeTagRefreshConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeBoxFolderConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeBoxSaveConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeSubmissionConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeAssistProposalConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeAssistTagProposalConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeAssistLineProposalConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeAssistNutritionLineConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeAssistRequestConfiguration());

        // The recipe box is one account's own (RP.1.19): no session, no rows.
        modelBuilder.Entity<RecipeBoxFolder>()
            .HasQueryFilter(folder => OwnerAccountId != null && folder.AccountId == OwnerAccountId);
        modelBuilder.Entity<RecipeBoxSave>()
            .HasQueryFilter(save => OwnerAccountId != null && save.AccountId == OwnerAccountId);

        // And a submission is the account's own record of having sent its recipe (RP.3.5): no session, no rows.
        modelBuilder.Entity<RecipeSubmission>()
            .HasQueryFilter(submission => OwnerAccountId != null && submission.AccountId == OwnerAccountId);

        // And an ask for AI help is the account's own record of having asked (RP.3.6), which is what its own limit
        // is counted from. The proposal the ask produces is the recipe's and carries no owner key.
        modelBuilder.Entity<RecipeAssistRequest>()
            .HasQueryFilter(request => OwnerAccountId != null && request.AccountId == OwnerAccountId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RefuseWritesForAnotherAccount();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RefuseWritesForAnotherAccount();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// The query filter guards reads; this guards writes (<c>IdentityDbContext</c>'s rule, PC-45). An account-owned
    /// row is added or changed only for the caller's own account, so a layer that passed the wrong id, or a host
    /// that registered no caller, fails loudly here instead of writing onto someone else's shelf. Deletes are left
    /// to erasure, which acts for an account that is going.
    /// </summary>
    private void RefuseWritesForAnotherAccount()
    {
        var owner = OwnerAccountId;
        foreach (var entry in ChangeTracker.Entries<IAccountOwned>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified && entry.Entity.AccountId != owner)
            {
                throw new InvalidOperationException(
                    $"A {entry.Metadata.ClrType.Name} may be written only for the caller's own account.");
            }
        }
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class RecipesDesignTimeFactory : ServiceDesignTimeDbContextFactory<RecipesDbContext>;
