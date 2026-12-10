using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Pages;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class BlockIndexNames
{
    public const string Siblings = "IX_Blocks_PageId_ParentBlockId_SortKey";

    public const string PlainTextTrgm = "IX_Blocks_PlainText_Trgm";
}

internal sealed class BlockConfiguration : IEntityTypeConfiguration<Block>
{
    public void Configure(EntityTypeBuilder<Block> builder)
    {
        builder.ToTable("Blocks");

        builder.HasKey(block => block.Id);

        builder.Property(block => block.Id).ValueGeneratedNever();

        builder.Property(block => block.PageId).IsRequired();

        builder.Property(block => block.Type).HasMaxLength(Block.MaxTypeLength).IsRequired();

        builder.Property(block => block.ContentJson).IsRequired();

        builder.Property(block => block.PlainText).IsRequired();

        builder.Property(block => block.SortKey).HasMaxLength(Block.MaxSortKeyLength).UseCollation("C").IsRequired();

        builder.Property(block => block.Version).IsRequired().IsConcurrencyToken();

        builder.Property(block => block.CreatedAtUtc).IsRequired();

        builder.Property(block => block.UpdatedAtUtc).IsRequired();

        builder
            .HasIndex(block => new
            {
                block.PageId,
                block.ParentBlockId,
                block.SortKey,
            })
            .HasDatabaseName(BlockIndexNames.Siblings);

        builder
            .HasIndex(block => block.PlainText)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasDatabaseName(BlockIndexNames.PlainTextTrgm);

        builder.HasOne<Page>().WithMany().HasForeignKey(block => block.PageId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Block>().WithMany().HasForeignKey(block => block.ParentBlockId).OnDelete(DeleteBehavior.NoAction);
    }
}
