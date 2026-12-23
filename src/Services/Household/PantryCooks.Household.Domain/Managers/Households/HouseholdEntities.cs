using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.Household.Domain.Managers.Households;

/// <summary>
/// A household (AC-02, RP.5.1): the tenant that shopping lists, plans and the pantry belong to. Named for what it is the
/// root of, because <c>Household</c> alone is this service's namespace.
/// </summary>
public sealed class HouseholdRoot
{
    public Guid Id { get; set; }

    /// <summary>
    /// Its address: random, never made from the name and never changed (PC-408). A name in a URL would be in browser
    /// histories and logs, and would go stale the first time the household was renamed.
    /// </summary>
    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>One of <see cref="HouseholdKinds"/>, set when it is made and never changed.</summary>
    public string Kind { get; set; } = HouseholdKinds.Shared;

    /// <summary>
    /// Whose personal household this is; null for a shared one. Unique, which is what makes "every account has one"
    /// true of the database however many requests and deliveries try to create it at once.
    /// </summary>
    public Guid? PersonalAccountId { get; set; }

    /// <summary>
    /// How many people are in it. Moved by one conditional <c>UPDATE</c> at the start of every change to who belongs, so
    /// it is the household's lock as well: two people joining cannot both take the last place, and somebody joining
    /// cannot meet an owner closing the household behind them.
    /// </summary>
    public int MemberCount { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The name's version. Who belongs does not spend it.</summary>
    public int Version { get; set; } = 1;
}

/// <summary>One person's place in one household.</summary>
public sealed class HouseholdMember : IHouseholdOwned
{
    /// <summary>How other members name this one in a request. Never the account id, which no answer carries.</summary>
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public Guid AccountId { get; set; }

    /// <summary>One of <see cref="HouseholdRoles"/>. A household has exactly one owner, which the database enforces.</summary>
    public string Role { get; set; } = HouseholdRoles.Member;

    /// <summary>
    /// What this person chose to be called here (PC-410). Null only in a personal household, where nobody else reads it.
    /// </summary>
    public string? DisplayName { get; set; }

    public DateTimeOffset JoinedAt { get; set; }
}

/// <summary>
/// One invitation into a household, for one person (PC-409). The token itself is in the link and nowhere else: this row
/// has its hash, so reading the table lets nobody in.
/// </summary>
public sealed class HouseholdInvitation : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    /// <summary>SHA-256 of the token, in hex.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>
    /// Where it was emailed, so the owner can tell one waiting invitation from another; null for a link. It decides
    /// nothing about who may accept, and is cleared the moment the invitation is used or cancelled.
    /// </summary>
    public string? InvitedEmail { get; set; }

    public Guid InvitedByAccountId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? AcceptedAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }
}

/// <summary>
/// That an account made an invitation, and when: what its daily allowance is counted from. Its own row, because the
/// invitation goes with its household and closing one must not buy another day's worth.
/// </summary>
public sealed class InvitationMade : IAccountOwned
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public DateTimeOffset MadeAt { get; set; }
}

/// <summary>
/// The record of a change to who belongs to a household (<c>.claude/rules/auth.md</c>, "Sensitive operations"): who it
/// was about, who did it and when. Written in the change's own transaction and never edited, save that an account's
/// deletion clears whom it names.
/// </summary>
public sealed class HouseholdActivity : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    /// <summary>One of <see cref="HouseholdActivityKinds"/>.</summary>
    public string Kind { get; set; } = string.Empty;

    public Guid? SubjectAccountId { get; set; }

    /// <summary>Null when nobody asked: an owner's account was deleted and the household passed on.</summary>
    public Guid? ActorAccountId { get; set; }

    public DateTimeOffset At { get; set; }
}

/// <summary>
/// The tombstone of a deleted account: nothing of its is written once this exists. A session outlives its account by a
/// few minutes, and <c>AccountRegistered</c> may be delivered after <c>AccountDeletionRequested</c>; either would
/// otherwise give a household to an account that is gone.
/// </summary>
public sealed class HouseholdAccountErasure
{
    public Guid AccountId { get; set; }

    public DateTimeOffset ErasedAt { get; set; }
}

internal sealed class HouseholdRootConfiguration : IEntityTypeConfiguration<HouseholdRoot>
{
    public void Configure(EntityTypeBuilder<HouseholdRoot> builder)
    {
        builder.ToTable("Households");
        builder.HasKey(household => household.Id);
        builder.Property(household => household.Id).ValueGeneratedNever();
        builder.Property(household => household.Slug).HasMaxLength(HouseholdLimits.SlugLength).IsRequired();
        builder.Property(household => household.Name).HasMaxLength(HouseholdLimits.Name).IsRequired();
        builder.Property(household => household.Kind).HasMaxLength(20).IsRequired();
        builder.Property(household => household.Version).IsConcurrencyToken();
        builder.HasIndex(household => household.Slug).IsUnique();
        builder.HasIndex(household => household.PersonalAccountId).IsUnique();
    }
}

internal sealed class HouseholdMemberConfiguration : IEntityTypeConfiguration<HouseholdMember>
{
    public void Configure(EntityTypeBuilder<HouseholdMember> builder)
    {
        builder.ToTable("HouseholdMembers");
        builder.HasKey(member => member.Id);
        builder.Property(member => member.Id).ValueGeneratedNever();
        builder.Property(member => member.Role).HasMaxLength(20).IsRequired();
        builder.Property(member => member.DisplayName).HasMaxLength(HouseholdLimits.MemberName);
        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(member => member.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(member => new { member.HouseholdId, member.AccountId }).IsUnique();
        builder.HasIndex(member => member.AccountId);
        builder.HasIndex(member => member.HouseholdId, "IX_HouseholdMembers_OneOwner")
            .IsUnique()
            .HasFilter($"[Role] = '{HouseholdRoles.Owner}'");
    }
}

internal sealed class HouseholdInvitationConfiguration : IEntityTypeConfiguration<HouseholdInvitation>
{
    public void Configure(EntityTypeBuilder<HouseholdInvitation> builder)
    {
        builder.ToTable("HouseholdInvitations");
        builder.HasKey(invitation => invitation.Id);
        builder.Property(invitation => invitation.Id).ValueGeneratedNever();
        builder.Property(invitation => invitation.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(invitation => invitation.InvitedEmail).HasMaxLength(HouseholdLimits.Email);
        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(invitation => invitation.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(invitation => invitation.TokenHash).IsUnique();
        builder.HasIndex(invitation => invitation.HouseholdId);
        builder.HasIndex(invitation => invitation.InvitedByAccountId);
        builder.HasIndex(invitation => invitation.ExpiresAt);
    }
}

internal sealed class InvitationMadeConfiguration : IEntityTypeConfiguration<InvitationMade>
{
    public void Configure(EntityTypeBuilder<InvitationMade> builder)
    {
        builder.ToTable("InvitationsMade");
        builder.HasKey(made => made.Id);
        builder.Property(made => made.Id).ValueGeneratedNever();
        builder.HasIndex(made => new { made.AccountId, made.MadeAt });
        builder.HasIndex(made => made.MadeAt);
    }
}

internal sealed class HouseholdActivityConfiguration : IEntityTypeConfiguration<HouseholdActivity>
{
    public void Configure(EntityTypeBuilder<HouseholdActivity> builder)
    {
        builder.ToTable("HouseholdActivity");
        builder.HasKey(activity => activity.Id);
        builder.Property(activity => activity.Id).ValueGeneratedNever();
        builder.Property(activity => activity.Kind).HasMaxLength(20).IsRequired();
        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(activity => activity.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(activity => new { activity.HouseholdId, activity.At });
        builder.HasIndex(activity => activity.SubjectAccountId);
        builder.HasIndex(activity => activity.ActorAccountId);
    }
}

internal sealed class HouseholdAccountErasureConfiguration : IEntityTypeConfiguration<HouseholdAccountErasure>
{
    public void Configure(EntityTypeBuilder<HouseholdAccountErasure> builder)
    {
        builder.ToTable("HouseholdAccountErasures");
        builder.HasKey(erasure => erasure.AccountId);
        builder.Property(erasure => erasure.AccountId).ValueGeneratedNever();
    }
}
