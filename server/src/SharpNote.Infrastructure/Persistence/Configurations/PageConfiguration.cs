using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class PageIndexNames
{
    public const string NotebookSlug = "IX_Pages_NotebookId_Slug";

    public const string Siblings = "IX_Pages_NotebookId_ParentId_SortKey";

    public const string Trash = "IX_Pages_NotebookId_TrashedAtUtc";

    public const string TrashRoot = "IX_Pages_NotebookId_TrashedRootId";

    public const string TitleTrgm = "IX_Pages_Title_Trgm";

    public const string NotebookActiveUpdated = "IX_Pages_NotebookId_Active_UpdatedAtUtc";
}

internal sealed class PageConfiguration : IEntityTypeConfiguration<Page>
{
    public void Configure(EntityTypeBuilder<Page> builder)
    {
        builder.ToTable("Pages");

        builder.HasKey(page => page.Id);

        builder.Property(page => page.Id).ValueGeneratedNever();

        builder.Property(page => page.NotebookId).IsRequired();

        builder.Property(page => page.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();

        builder.Property(page => page.Title).HasMaxLength(Page.MaxTitleLength).IsRequired();

        builder.Property(page => page.Slug).HasMaxLength(PageSlug.MaxLength).IsRequired();

        builder.Property(page => page.SortKey).HasMaxLength(Page.MaxSortKeyLength).UseCollation("C").IsRequired();

        builder.Property(page => page.IsArchived).IsRequired();

        builder.Property(page => page.CreatedAtUtc).IsRequired();

        builder.Property(page => page.UpdatedAtUtc).IsRequired();

        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(page => new { page.NotebookId, page.Slug }).IsUnique().HasDatabaseName(PageIndexNames.NotebookSlug);

        builder
            .HasIndex(page => new
            {
                page.NotebookId,
                page.ParentId,
                page.SortKey,
            })
            .HasDatabaseName(PageIndexNames.Siblings);

        builder.HasIndex(page => new { page.NotebookId, page.TrashedAtUtc }).HasDatabaseName(PageIndexNames.Trash);

        builder.HasIndex(page => new { page.NotebookId, page.TrashedRootId }).HasDatabaseName(PageIndexNames.TrashRoot);

        builder.HasIndex(page => page.Title).HasMethod("gin").HasOperators("gin_trgm_ops").HasDatabaseName(PageIndexNames.TitleTrgm);

        builder
            .HasIndex(page => new { page.NotebookId, page.UpdatedAtUtc })
            .IsDescending(false, true)
            .HasFilter("\"TrashedAtUtc\" IS NULL")
            .HasDatabaseName(PageIndexNames.NotebookActiveUpdated);

        builder.HasOne<Notebook>().WithMany().HasForeignKey(page => page.NotebookId).OnDelete(DeleteBehavior.Cascade);
    }
}
