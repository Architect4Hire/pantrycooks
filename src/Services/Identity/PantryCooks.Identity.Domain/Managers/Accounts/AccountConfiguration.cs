using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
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
        builder.HasIndex(account => account.NormalizedUserName).HasDatabaseName("UserNameIndex").IsUnique();
        builder.HasIndex(account => account.NormalizedEmail).HasDatabaseName("EmailIndex");

        builder.Property(account => account.ConcurrencyStamp).IsConcurrencyToken();
        builder.Property(account => account.UserName).HasMaxLength(AccountPolicy.EmailMaxLength);
        builder.Property(account => account.NormalizedUserName).HasMaxLength(AccountPolicy.EmailMaxLength);
        builder.Property(account => account.Email).HasMaxLength(AccountPolicy.EmailMaxLength);
        builder.Property(account => account.NormalizedEmail).HasMaxLength(AccountPolicy.EmailMaxLength);
        builder.Property(account => account.PhoneNumber).HasMaxLength(256);

        builder.Property(account => account.DisplayName).HasMaxLength(AccountPolicy.DisplayNameMaxLength).IsRequired();
        builder.Property(account => account.CreatedAt).IsRequired();

        // Stable by construction (PC-40): unique, and an update that changes it throws rather than saving.
        builder.Property(account => account.ExternalAccountId).IsRequired().ValueGeneratedNever()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.HasIndex(account => account.ExternalAccountId).HasDatabaseName("ExternalAccountIdIndex").IsUnique();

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
