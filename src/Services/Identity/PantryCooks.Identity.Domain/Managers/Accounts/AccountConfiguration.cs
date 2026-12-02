using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Identity.Domain.Managers.Accounts;

/// <summary>
/// ASP.NET Core Identity's user mapping (as <c>IdentityUserContext</c> declares it), under PantryCooks' own table
/// name and with the account's own columns.
/// </summary>
internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("Accounts");
        builder.HasKey(account => account.Id);
        builder.Property(account => account.Id).ValueGeneratedNever();

        // The user name is the email address, so this unique index is also what makes one account per address
        // hold under two registrations racing each other.
        //
        // The filter is stated rather than left to EF Core's SQL Server convention, which adds the same one to a
        // unique index on a nullable column. It is not decoration: a deleted account is a tombstone whose user
        // name is null (AccountDataMap), SQL Server's unique index counts nulls as equal, and without the filter
        // exactly one account could ever be deleted. Saying it here means turning the convention off cannot
        // silently take it away. This is also the loose end RP.0.6's review left for RP.0.8 ("the erasure must
        // free both normalized columns while keeping the id"): the index needed no change, and now says why.
        builder.HasIndex(account => account.NormalizedUserName)
            .HasDatabaseName("UserNameIndex")
            .IsUnique()
            .HasFilter("[NormalizedUserName] IS NOT NULL");

        // Identity's own EmailIndex is not unique, and its unique-email check runs only in UserManager. Uniqueness
        // held anyway, because the user name is the email, but it held on the wrong column: a change-of-address flow
        // that set Email without UserName would have broken "one address, one account" silently. The Pantry family
        // link joins accounts on a confirmed address (PC-39), so that invariant is the database's here, on the
        // column the link reads. Null stays allowed, as Identity permits an account with no address.
        builder.HasIndex(account => account.NormalizedEmail)
            .HasDatabaseName("EmailIndex")
            .IsUnique()
            .HasFilter("[NormalizedEmail] IS NOT NULL");

        builder.Property(account => account.ConcurrencyStamp).IsConcurrencyToken();
        builder.Property(account => account.UserName).HasMaxLength(AccountPolicy.EmailMaxLength);
        builder.Property(account => account.NormalizedUserName).HasMaxLength(AccountPolicy.EmailMaxLength);
        builder.Property(account => account.Email).HasMaxLength(AccountPolicy.EmailMaxLength);
        builder.Property(account => account.NormalizedEmail).HasMaxLength(AccountPolicy.EmailMaxLength);
        builder.Property(account => account.PhoneNumber).HasMaxLength(256);

        builder.Property(account => account.DisplayName).HasMaxLength(AccountPolicy.DisplayNameMaxLength).IsRequired();
        builder.Property(account => account.CreatedAt).IsRequired();

        // Indexed because every account read filters on it (AccountQueries.Living), and a tombstone must never
        // be read as an account.
        builder.HasIndex(account => account.DeletedAt);

        builder.HasMany<IdentityUserRole<Guid>>().WithOne().HasForeignKey(role => role.UserId).IsRequired();
    }
}

/// <summary>Identity's role mapping, with the four platform roles seeded.</summary>
internal sealed class RoleConfiguration : IEntityTypeConfiguration<IdentityRole<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityRole<Guid>> builder)
    {
        builder.ToTable("Roles");
        builder.HasKey(role => role.Id);
        builder.HasIndex(role => role.NormalizedName).HasDatabaseName("RoleNameIndex").IsUnique();
        builder.Property(role => role.ConcurrencyStamp).IsConcurrencyToken();
        builder.Property(role => role.Name).HasMaxLength(256);
        builder.Property(role => role.NormalizedName).HasMaxLength(256);

        builder.HasMany<IdentityUserRole<Guid>>().WithOne().HasForeignKey(accountRole => accountRole.RoleId).IsRequired();

        // Fixed ids and stamps: seed data is compared by value, so a generated one would rewrite the rows in every
        // migration.
        builder.HasData(PlatformRoles.All.Select(role => new IdentityRole<Guid>
        {
            Id = role.Id,
            Name = role.Name,
            NormalizedName = role.Name.ToUpperInvariant(),
            ConcurrencyStamp = role.Id.ToString("N"),
        }));
    }
}

/// <summary>Which account holds which platform role.</summary>
internal sealed class AccountRoleConfiguration : IEntityTypeConfiguration<IdentityUserRole<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserRole<Guid>> builder)
    {
        builder.ToTable("AccountRoles");
        builder.HasKey(accountRole => new { accountRole.UserId, accountRole.RoleId });
    }
}
