using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Domain.Managers.Profiles;

internal sealed class CommunityProfileConfiguration : IEntityTypeConfiguration<CommunityProfile>
{
    public void Configure(EntityTypeBuilder<CommunityProfile> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Profiles");
        builder.HasKey(profile => profile.Id);
        builder.Property(profile => profile.Id).ValueGeneratedNever();

        builder.Property(profile => profile.Handle).IsRequired().HasMaxLength(ProfileLengths.Handle);
        builder.Property(profile => profile.DisplayName).IsRequired().HasMaxLength(ProfileLengths.DisplayName);
        builder.Property(profile => profile.PublishedDisplayName).HasMaxLength(ProfileLengths.DisplayName);
        builder.Property(profile => profile.Bio).HasMaxLength(ProfileLengths.Bio);
        builder.Property(profile => profile.PublishedBio).HasMaxLength(ProfileLengths.Bio);
        builder.Property(profile => profile.ContentState).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(profile => profile.Visibility).IsRequired().HasMaxLength(ModerationLengths.Code);

        // The moderator's words, bounded as the queue's reason is: the same sentence is written to both, and one the
        // queue would refuse must not be accepted here (RP.3.1, RP.3.2).
        builder.Property(profile => profile.ContentReason).HasMaxLength(ModerationLengths.Reason);
        builder.Property(profile => profile.Version).IsConcurrencyToken();

        // One profile per account, in the database: two requests racing to create one collide here rather than
        // making a second row, and the loser is retried as the replace it always was. No filter, because the row is
        // deleted with the account rather than losing whom it names.
        builder.HasIndex(profile => profile.AccountId)
            .IsUnique()
            .HasDatabaseName("UX_Profiles_Account");

        // The public address. Unique over every profile, published or waiting: a handle is taken the moment it is
        // chosen, or two cooks could both be told it was free and the second would lose the name after a moderator
        // had passed it.
        builder.HasIndex(profile => profile.Handle)
            .IsUnique()
            .HasDatabaseName("UX_Profiles_Handle");
    }
}

internal sealed class ProfileEditConfiguration : IEntityTypeConfiguration<ProfileEdit>
{
    public void Configure(EntityTypeBuilder<ProfileEdit> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ProfileEdits");
        builder.HasKey(edit => edit.Id);
        builder.Property(edit => edit.Id).ValueGeneratedNever();

        // The allowance counts an account's own sends in a rolling day, and the erasure finds them all.
        builder.HasIndex(edit => new { edit.AccountId, edit.SentAt })
            .HasDatabaseName("IX_ProfileEdits_Account");
    }
}
