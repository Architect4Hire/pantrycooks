using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Managers.Contributors;

internal sealed class ContributorConfiguration : IEntityTypeConfiguration<EditorialContributor>
{
    public void Configure(EntityTypeBuilder<EditorialContributor> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Contributors");

        // The item is the key: a contributor's page and the body hanging off it are one thing, so there is no state
        // in which a profile exists without the page it is read at.
        builder.HasKey(contributor => contributor.ItemId);
        builder.Property(contributor => contributor.ItemId).ValueGeneratedNever();

        builder.Property(contributor => contributor.Origin).IsRequired().HasMaxLength(EditorialLengths.Code);
        builder.Property(contributor => contributor.ExternalUrl).HasMaxLength(ContributorLengths.ExternalUrl);

        builder
            .HasOne<EditorialItem>()
            .WithOne()
            .HasForeignKey<EditorialContributor>(contributor => contributor.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // What the erasure finds. Sparse in effect: most contributors have no account at all.
        builder.HasIndex(contributor => contributor.AccountId).HasDatabaseName("IX_Contributors_Account");
    }
}

internal sealed class BylineConfiguration : IEntityTypeConfiguration<EditorialByline>
{
    public void Configure(EntityTypeBuilder<EditorialByline> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ItemBylines");

        // One row per contributor on one piece, which the key enforces: a save that named somebody twice would
        // otherwise print their name twice under the title.
        builder.HasKey(byline => new { byline.ItemId, byline.ContributorItemId });

        builder
            .HasOne<EditorialItem>()
            .WithMany()
            .HasForeignKey(byline => byline.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // The contributor's side refuses rather than cascading: a profile taken out from under a published byline
        // would leave a name on a page with nothing behind it. Nothing deletes an editorial item in any case.
        builder
            .HasOne<EditorialItem>()
            .WithMany()
            .HasForeignKey(byline => byline.ContributorItemId)
            .OnDelete(DeleteBehavior.Restrict);

        // Every piece a contributor is bylined on, which is what a profile page would list and what the desk checks
        // before it lets a profile go.
        builder
            .HasIndex(byline => byline.ContributorItemId)
            .HasDatabaseName("IX_ItemBylines_Contributor");
    }
}
