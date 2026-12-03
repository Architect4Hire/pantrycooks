using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain;

/// <summary>
/// The Identity service's context, in the <c>identity</c> schema: accounts, the platform roles and who holds them,
/// the Data Protection keys its email and reset tokens are protected with, and the outbox every service has.
/// </summary>
/// <remarks>
/// <para>
/// It derives from <see cref="ServiceDbContext"/>, not from ASP.NET Core Identity's own context, so it maps
/// Identity's tables itself: only the three a local, password-only account uses (users, roles, user roles). There
/// are no external logins (PC-31), no authenticator keys (PC-32) and no claims, so <c>AspNetUserLogins</c>,
/// <c>AspNetUserTokens</c> and the two claims tables do not exist. Identity's EF stores need only a
/// <see cref="DbContext"/> with the sets they use.
/// </para>
/// <para>
/// The account itself is not filtered: every read of it is by its own id, from the session or from a token the
/// account was sent, and nothing lists accounts. What an account owns (<see cref="IAccountOwned"/>: its preferences)
/// has a global query filter on the session's account, so a read with no session or for another account finds
/// nothing (<c>.claude/rules/tenancy.md</c>, "Persistence").
/// </para>
/// </remarks>
public sealed class IdentityDbContext : ServiceDbContext, IDataProtectionKeyContext
{
    public const string SchemaName = "identity";

    private readonly ICurrentCaller? caller;

    /// <summary>For the MigrationService and design time, where there is no caller and no owned row is read.</summary>
    public IdentityDbContext(DbContextOptions<IdentityDbContext> options)
        : base(options)
    {
    }

    /// <summary>For a request or a handler: owned rows are filtered to the caller's account.</summary>
    public IdentityDbContext(DbContextOptions<IdentityDbContext> options, ICurrentCaller caller)
        : base(options)
    {
        this.caller = caller;
    }

    /// <summary>
    /// The account owned rows are filtered to: the session's, or none. Read by the query filter on every query, so a
    /// context follows its caller.
    /// </summary>
    private Guid? OwnerAccountId => Guid.TryParse(caller?.AccountId, out var accountId) ? accountId : null;

    public override string Schema => SchemaName;

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<IdentityRole<Guid>> Roles => Set<IdentityRole<Guid>>();

    public DbSet<IdentityUserRole<Guid>> AccountRoles => Set<IdentityUserRole<Guid>>();

    /// <summary>The key ring Identity's tokens are protected with, so a link works on any instance and after a restart.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<AccountPreferences> AccountPreferences => Set<AccountPreferences>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new AccountConfiguration());
        modelBuilder.ApplyConfiguration(new RoleConfiguration());
        modelBuilder.ApplyConfiguration(new AccountRoleConfiguration());
        modelBuilder.Entity<DataProtectionKey>().ToTable("DataProtectionKeys");
        modelBuilder.ApplyConfiguration(new AccountPreferencesConfiguration());
        modelBuilder.Entity<AccountPreferences>()
            .HasQueryFilter(preferences => OwnerAccountId != null && preferences.AccountId == OwnerAccountId);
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
    /// The query filter guards reads; this guards writes. An account-owned row is added or changed only for the
    /// caller's own account, so a layer that passed the wrong id, or a host that registered no caller (and so got
    /// the one-argument constructor), fails loudly here instead of writing outside the caller's scope or reporting a
    /// misleading stale save. Deletes are left to erasure, which acts for an account that is going.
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
internal sealed class IdentityDesignTimeFactory : ServiceDesignTimeDbContextFactory<IdentityDbContext>;
