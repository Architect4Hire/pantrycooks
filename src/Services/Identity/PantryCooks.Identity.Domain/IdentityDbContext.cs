using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;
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
/// No account here is household- or account-filtered: every read is by the account's own id, from the session or
/// from a token the account was sent, and nothing lists accounts. <see cref="AccountPreferences"/> is
/// account-owned data (RP.0.7) and is keyed by that same id, so the owner key is its primary key and no read can
/// widen past one account. <see cref="AccountConsentDecisions"/> and <see cref="AccountExports"/> (RP.0.8) are
/// account-owned too, keyed by the account and read only by it; <c>AccountDataMap</c> is the list of what
/// deleting an account does to every table here, and a test holds it to this model.
/// </para>
/// </remarks>
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options)
    : ServiceDbContext(options), IDataProtectionKeyContext
{
    public const string SchemaName = "identity";

    public override string Schema => SchemaName;

    public DbSet<Account> Accounts => Set<Account>();

    /// <summary>One row per account: its diets, allergens, dislikes and the rest (AC-03). Account-owned.</summary>
    public DbSet<AccountPreferences> AccountPreferences => Set<AccountPreferences>();

    /// <summary>
    /// Every privacy decision, as it was taken (AC-05, NF-09). Append-only: the latest row per purpose is the
    /// current state, and the rest is the proof of when consent was given and withdrawn. Account-owned.
    /// </summary>
    public DbSet<AccountConsentDecision> AccountConsentDecisions => Set<AccountConsentDecision>();

    /// <summary>One row per export the account has asked for (AC-05). Account-owned; it holds no archive.</summary>
    public DbSet<AccountExport> AccountExports => Set<AccountExport>();

    public DbSet<IdentityRole<Guid>> Roles => Set<IdentityRole<Guid>>();

    public DbSet<IdentityUserRole<Guid>> AccountRoles => Set<IdentityUserRole<Guid>>();

    /// <summary>The key ring Identity's tokens are protected with, so a link works on any instance and after a restart.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new AccountConfiguration());
        modelBuilder.ApplyConfiguration(new PreferencesConfiguration());
        modelBuilder.ApplyConfiguration(new ConsentDecisionConfiguration());
        modelBuilder.ApplyConfiguration(new AccountExportConfiguration());
        modelBuilder.ApplyConfiguration(new RoleConfiguration());
        modelBuilder.ApplyConfiguration(new AccountRoleConfiguration());
        modelBuilder.Entity<DataProtectionKey>().ToTable("DataProtectionKeys");
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class IdentityDesignTimeFactory : ServiceDesignTimeDbContextFactory<IdentityDbContext>;
