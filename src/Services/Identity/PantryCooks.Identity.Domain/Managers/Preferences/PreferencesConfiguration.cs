using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Managers.Preferences;

/// <summary>
/// <c>identity.AccountPreferences</c>: one row per account, keyed by the account, removed with it.
/// </summary>
internal sealed class PreferencesConfiguration : IEntityTypeConfiguration<AccountPreferences>
{
    public void Configure(EntityTypeBuilder<AccountPreferences> builder)
    {
        builder.ToTable("AccountPreferences");

        // The owner key is the key: a read is keyed by the account the session named, and there is no row this
        // account could reach that is not its own (.claude/rules/tenancy.md, "Persistence").
        builder.HasKey(preferences => preferences.AccountId);
        builder.Property(preferences => preferences.AccountId).ValueGeneratedNever();

        builder.HasOne<Account>()
            .WithOne()
            .HasForeignKey<AccountPreferences>(preferences => preferences.AccountId)
            .OnDelete(DeleteBehavior.Cascade);

        // Primitive collections: one JSON column each on SQL Server and on SQLite alike. Sensitive values, so
        // nothing indexes or projects them.
        builder.PrimitiveCollection(preferences => preferences.Diets).IsRequired();
        builder.PrimitiveCollection(preferences => preferences.Allergens).IsRequired();
        builder.PrimitiveCollection(preferences => preferences.Dislikes).IsRequired();

        // The wire spelling is the stored spelling, so a key read from the database needs no second table to
        // explain it. The column only ever holds what this service wrote, so a value outside the list is a row
        // someone else changed: it throws rather than reading as the first option, which would silently turn a
        // person's metric setting into US.
        builder.Property(preferences => preferences.Units)
            .HasConversion(
                units => PreferenceVocabulary.Wire(units),
                value => PreferenceVocabulary.RequireUnitSystem(value))
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(preferences => preferences.Skill)
            .HasConversion(
                skill => PreferenceVocabulary.Wire(skill),
                value => PreferenceVocabulary.RequireSkillLevel(value))
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(preferences => preferences.DefaultStoreName).HasMaxLength(PreferencePolicy.StoreNameMaxLength);

        builder.Property(preferences => preferences.Version).IsConcurrencyToken().IsRequired();
        builder.Property(preferences => preferences.UpdatedAt).IsRequired();
    }
}
