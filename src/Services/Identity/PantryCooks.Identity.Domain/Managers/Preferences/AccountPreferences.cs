using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Managers.Preferences;

/// <summary>
/// One account's preferences (AC-03): account-owned, at most one row per account, keyed by the account itself.
/// </summary>
/// <remarks>
/// Diets and allergens are sensitive (NF-09): they are never logged, never put in a URL, and leave Identity for no
/// other service until a member shares them with a household (<c>.claude/rules/tenancy.md</c>). They are protected at
/// rest by the database's own encryption in deployment (RP.0.7, the owner's choice). An empty allergen list means
/// the person has told us of none, never that they have none.
/// </remarks>
public sealed class AccountPreferences : IAccountOwned
{
    public Guid AccountId { get; set; }

    /// <summary>Diet keys from <see cref="PreferenceChoices.Diets"/>, in that list's order.</summary>
    public List<string> Diets { get; set; } = [];

    /// <summary>Allergen keys from <see cref="PreferenceChoices.Allergens"/>, in that list's order.</summary>
    public List<string> Allergens { get; set; } = [];

    /// <summary>What the person would rather not eat, in their own words (linked to Catalog's ingredients later).</summary>
    public List<string> Dislikes { get; set; } = [];

    /// <summary>A key from <see cref="PreferenceChoices.SkillLevels"/>, or null when not told.</summary>
    public string? SkillLevel { get; set; }

    /// <summary>A key from <see cref="PreferenceChoices.UnitSystems"/>.</summary>
    public string UnitSystem { get; set; } = PreferenceChoices.UsUnits;

    /// <summary>How many the person usually cooks for, or null when not told.</summary>
    public int? HouseholdSize { get; set; }

    /// <summary>Bumped by every save; a save names the version it was made from, so a stale one is refused.</summary>
    public int Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class AccountPreferencesConfiguration : IEntityTypeConfiguration<AccountPreferences>
{
    public void Configure(EntityTypeBuilder<AccountPreferences> builder)
    {
        builder.ToTable("AccountPreferences");
        builder.HasKey(preferences => preferences.AccountId);
        builder.Property(preferences => preferences.AccountId).ValueGeneratedNever();

        // Removed with the account (RP.0.8's erasure deletes the account row).
        builder.HasOne<Account>().WithOne().HasForeignKey<AccountPreferences>(preferences => preferences.AccountId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.PrimitiveCollection(preferences => preferences.Diets).IsRequired();
        builder.PrimitiveCollection(preferences => preferences.Allergens).IsRequired();
        builder.PrimitiveCollection(preferences => preferences.Dislikes).IsRequired();
        builder.Property(preferences => preferences.SkillLevel).HasMaxLength(32);
        builder.Property(preferences => preferences.UnitSystem).HasMaxLength(32).IsRequired();
        builder.Property(preferences => preferences.Version).IsConcurrencyToken();
        builder.Property(preferences => preferences.UpdatedAt).IsRequired();
    }
}
