using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Managers.Articles;

internal sealed class ArticleBlockConfiguration : IEntityTypeConfiguration<ArticleBlock>
{
    public void Configure(EntityTypeBuilder<ArticleBlock> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ArticleBlocks");

        builder.HasKey(block => block.Id);
        builder.Property(block => block.Id).ValueGeneratedNever();

        builder.Property(block => block.Kind).IsRequired().HasMaxLength(EditorialLengths.Code);
        builder.Property(block => block.Text).HasMaxLength(ArticleLengths.List);

        builder
            .HasOne<EditorialItem>()
            .WithMany()
            .HasForeignKey(block => block.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // The body, in the order a reader reads it: one read per article, by the article.
        builder
            .HasIndex(block => new { block.ItemId, block.Position })
            .HasDatabaseName("IX_ArticleBlocks_Article");
    }
}
