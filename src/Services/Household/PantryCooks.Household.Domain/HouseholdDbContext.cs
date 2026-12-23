using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Household.Domain.Managers.DataRights;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Catalog;
using PantryCooks.Household.Domain.Managers.MealPlans;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Domain.Managers.Stores;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain;

/// <summary>
/// The Household service's context, in the <c>household</c> schema (AC-02, RP.5.1): households, who belongs to them and
/// the invitations into them, and the outbox, inbox, idempotency, admin-audit and funnel tables every service has.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is where one household is kept from another.</b> Everything <see cref="IHouseholdOwned"/> has a global query
/// filter on the household the request entered (<see cref="IHouseholdContext"/>), and an entity added later takes the
/// same one. A request that has entered no household finds no household's rows, with one exception that is how it finds
/// a household to enter: the caller's own memberships, and the households they are in.
/// </para>
/// <para>
/// The filter guards reads; <see cref="RefuseWritesOutsideTheScope"/> guards writes. Every table is listed in
/// <see cref="HouseholdAccountData.Tables"/> with what an account's deletion does to it (RP.0.8).
/// </para>
/// </remarks>
public sealed class HouseholdDbContext : ServiceDbContext
{
    public const string SchemaName = "household";

    private readonly ICurrentCaller? caller;
    private readonly IHouseholdContext? household;

    /// <summary>For the MigrationService and design time, where there is no caller and no owned row is read.</summary>
    public HouseholdDbContext(DbContextOptions<HouseholdDbContext> options)
        : base(options)
    {
    }

    /// <summary>For a request or a handler: owned rows are filtered to the household entered, or to the caller.</summary>
    public HouseholdDbContext(DbContextOptions<HouseholdDbContext> options, ICurrentCaller caller, IHouseholdContext household)
        : base(options)
    {
        this.caller = caller;
        this.household = household;
    }

    public override string Schema => SchemaName;

    /// <summary>Read by the filters on every query, so a context follows the household its request enters.</summary>
    private Guid? EnteredHouseholdId => household?.Current?.HouseholdId;

    /// <summary>The signed-in person. A service acting for somebody is not that person, so it owns nothing here.</summary>
    private Guid? OwnerAccountId =>
        caller is { IsUser: true } && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    /// <summary>
    /// Set only by the erasure of an account, which passes a household on and so writes in households nobody has
    /// entered. Everything else enters one first.
    /// </summary>
    internal bool ErasingAccount { get; set; }

    internal DbSet<HouseholdRoot> Households => Set<HouseholdRoot>();

    internal DbSet<HouseholdMember> HouseholdMembers => Set<HouseholdMember>();

    internal DbSet<HouseholdInvitation> HouseholdInvitations => Set<HouseholdInvitation>();

    /// <summary>What each account's daily allowance of invitations is counted from. Account-owned, and filtered.</summary>
    internal DbSet<InvitationMade> InvitationsMade => Set<InvitationMade>();

    internal DbSet<HouseholdActivity> HouseholdActivity => Set<HouseholdActivity>();

    /// <summary>The household's shopping lists (SL-01, RP.5.2).</summary>
    internal DbSet<ShoppingList> ShoppingLists => Set<ShoppingList>();

    /// <summary>What is on them.</summary>
    internal DbSet<ShoppingListLine> ShoppingListLines => Set<ShoppingListLine>();

    /// <summary>What is planned for each meal of each day (MP-01, RP.5.8).</summary>
    internal DbSet<MealPlanSlot> MealPlanSlots => Set<MealPlanSlot>();

    /// <summary>The meals the household is not cooking: eating out, or skipped (MP-13, RP.5.9).</summary>
    internal DbSet<MealPlanMarker> MealPlanMarkers => Set<MealPlanMarker>();

    /// <summary>Which accounts are gone. Not filtered: it holds an opaque id and an instant.</summary>
    internal DbSet<HouseholdAccountErasure> HouseholdAccountErasures => Set<HouseholdAccountErasure>();

    /// <summary>The household's stores and each one's aisle order (RP.5.4).</summary>
    internal DbSet<Store> Stores => Set<Store>();

    internal DbSet<StoreAisle> StoreAisles => Set<StoreAisle>();

    /// <summary>Household's copy of Catalog's ingredients and aisles (RP.5.4): platform reference data, nobody's.</summary>
    internal DbSet<CatalogIngredient> CatalogIngredients => Set<CatalogIngredient>();

    internal DbSet<CatalogAisle> CatalogAisles => Set<CatalogAisle>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new HouseholdRootConfiguration());
        modelBuilder.ApplyConfiguration(new HouseholdMemberConfiguration());
        modelBuilder.ApplyConfiguration(new HouseholdInvitationConfiguration());
        modelBuilder.ApplyConfiguration(new InvitationMadeConfiguration());
        modelBuilder.ApplyConfiguration(new HouseholdActivityConfiguration());
        modelBuilder.ApplyConfiguration(new HouseholdAccountErasureConfiguration());
        modelBuilder.ApplyConfiguration(new ShoppingListConfiguration());
        modelBuilder.ApplyConfiguration(new ShoppingListLineConfiguration());
        modelBuilder.ApplyConfiguration(new StoreConfiguration());
        modelBuilder.ApplyConfiguration(new StoreAisleConfiguration());
        ShoppingListStoreConfiguration.Configure(modelBuilder);
        modelBuilder.ApplyConfiguration(new MealPlanSlotConfiguration());
        modelBuilder.ApplyConfiguration(new MealPlanMarkerConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogIngredientConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogAisleConfiguration());

        // Before a household is entered: the caller's own places, and the households they are in. After: that household
        // alone, the caller's place in every other one included, so no feature can list members across two.
        modelBuilder.Entity<HouseholdRoot>().HasQueryFilter(root =>
            (EnteredHouseholdId != null && root.Id == EnteredHouseholdId)
            || (EnteredHouseholdId == null && OwnerAccountId != null
                && HouseholdMembers.Any(member => member.HouseholdId == root.Id && member.AccountId == OwnerAccountId)));
        modelBuilder.Entity<HouseholdMember>().HasQueryFilter(member =>
            (EnteredHouseholdId != null && member.HouseholdId == EnteredHouseholdId)
            || (EnteredHouseholdId == null && OwnerAccountId != null && member.AccountId == OwnerAccountId));

        modelBuilder.Entity<HouseholdInvitation>().HasQueryFilter(invitation =>
            EnteredHouseholdId != null && invitation.HouseholdId == EnteredHouseholdId);
        modelBuilder.Entity<HouseholdActivity>().HasQueryFilter(activity =>
            EnteredHouseholdId != null && activity.HouseholdId == EnteredHouseholdId);

        modelBuilder.Entity<ShoppingList>().HasQueryFilter(list =>
            EnteredHouseholdId != null && list.HouseholdId == EnteredHouseholdId);
        modelBuilder.Entity<ShoppingListLine>().HasQueryFilter(line =>
            EnteredHouseholdId != null && line.HouseholdId == EnteredHouseholdId);
        modelBuilder.Entity<Store>().HasQueryFilter(store =>
            EnteredHouseholdId != null && store.HouseholdId == EnteredHouseholdId);
        modelBuilder.Entity<StoreAisle>().HasQueryFilter(aisle =>
            EnteredHouseholdId != null && aisle.HouseholdId == EnteredHouseholdId);
        modelBuilder.Entity<MealPlanSlot>().HasQueryFilter(slot =>
            EnteredHouseholdId != null && slot.HouseholdId == EnteredHouseholdId);
        modelBuilder.Entity<MealPlanMarker>().HasQueryFilter(marker =>
            EnteredHouseholdId != null && marker.HouseholdId == EnteredHouseholdId);

        modelBuilder.Entity<InvitationMade>().HasQueryFilter(made =>
            OwnerAccountId != null && made.AccountId == OwnerAccountId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RefuseWritesOutsideTheScope();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RefuseWritesOutsideTheScope();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// A household-owned row is written only for the household the request entered, or for one being created in this very
    /// save, which cannot be anybody else's; an account-owned row only for the caller. A layer that passed the wrong id
    /// fails loudly here instead of writing into another household.
    /// </summary>
    private void RefuseWritesOutsideTheScope()
    {
        if (ErasingAccount)
        {
            return;
        }

        var entered = EnteredHouseholdId;
        var created = ChangeTracker.Entries<HouseholdRoot>()
            .Where(entry => entry.State is EntityState.Added)
            .Select(entry => entry.Entity.Id)
            .ToHashSet();

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var allowed = entry.Entity switch
            {
                HouseholdRoot root => root.Id == entered || created.Contains(root.Id),
                IHouseholdOwned owned => owned.HouseholdId == entered || created.Contains(owned.HouseholdId),
                IAccountOwned owned => owned.AccountId == OwnerAccountId,
                _ => true,
            };

            if (!allowed)
            {
                throw new InvalidOperationException(
                    $"A {entry.Metadata.ClrType.Name} may be written only for the household or the account the request acts for.");
            }
        }
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class HouseholdDesignTimeFactory : ServiceDesignTimeDbContextFactory<HouseholdDbContext>;
