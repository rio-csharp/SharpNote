using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class PageIndexNames
{
    public const string NotebookSlug = "IX_Pages_NotebookId_Slug";

    public const string ParentSiblings = "IX_Pages_ParentId_NotebookId_SortKey_Id";

    public const string TrashRoots = "IX_Pages_NotebookId_TrashRoots";

    public const string TrashedRootId = "IX_Pages_TrashedRootId";

    public const string TitleTrgm = "IX_Pages_Title_Trgm";

    public const string NotebookActiveUpdated = "IX_Pages_NotebookId_Active_UpdatedAtUtc";
}

internal sealed class PageConfiguration : IEntityTypeConfiguration<Page>
{
    public void Configure(EntityTypeBuilder<Page> builder)
    {
        builder.ToTable("Pages", table =>
        {
            table.HasCheckConstraint("CK_Pages_NotSelfParent", "\"ParentId\" IS DISTINCT FROM \"Id\"");
            table.HasCheckConstraint("CK_Pages_TrashMarkersTogether", "(\"TrashedAtUtc\" IS NULL) = (\"TrashedRootId\" IS NULL)");
            table.HasCheckConstraint(
                "CK_Pages_TrashRootParent",
                "\"TrashedRootId\" IS NULL OR ((\"TrashedRootId\" = \"Id\") = (\"ParentId\" IS NULL))"
            );
        });

        builder.HasKey(page => page.Id);

        builder.Property(page => page.Id).ValueGeneratedNever();

        builder.Property(page => page.NotebookId).IsRequired();

        builder.Property(page => page.Title).HasMaxLength(Page.MaxTitleLength).IsRequired();

        builder.Property(page => page.Icon).HasColumnType("text");

        builder.Property(page => page.Slug).HasMaxLength(PageSlug.MaxLength).IsRequired();

        builder.Property(page => page.SortKey).HasMaxLength(Page.MaxSortKeyLength).UseCollation("C").IsRequired();

        builder.Property(page => page.CreatedAtUtc).IsRequired();

        builder.Property(page => page.UpdatedAtUtc).IsRequired();

        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(page => new { page.NotebookId, page.Slug }).IsUnique().HasDatabaseName(PageIndexNames.NotebookSlug);

        builder
            .HasIndex(page => new
            {
                page.ParentId,
                page.NotebookId,
                page.SortKey,
                page.Id,
            })
            .HasDatabaseName(PageIndexNames.ParentSiblings);

        builder
            .HasIndex(page => new
            {
                page.NotebookId,
                page.TrashedAtUtc,
                page.Id,
            })
            .IsDescending(false, true, true)
            .HasFilter("\"TrashedAtUtc\" IS NOT NULL AND \"TrashedRootId\" = \"Id\"")
            .HasDatabaseName(PageIndexNames.TrashRoots);

        builder
            .HasIndex(page => page.TrashedRootId)
            .HasFilter("\"TrashedRootId\" IS NOT NULL")
            .HasDatabaseName(PageIndexNames.TrashedRootId);

        builder.HasIndex(page => page.Title).HasMethod("gin").HasOperators("gin_trgm_ops").HasDatabaseName(PageIndexNames.TitleTrgm);

        builder
            .HasIndex(page => new { page.NotebookId, page.UpdatedAtUtc })
            .IsDescending(false, true)
            .HasFilter("\"TrashedAtUtc\" IS NULL")
            .HasDatabaseName(PageIndexNames.NotebookActiveUpdated);

        builder.HasOne<Notebook>().WithMany().HasForeignKey(page => page.NotebookId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Page>().WithMany().HasForeignKey(page => page.ParentId).OnDelete(DeleteBehavior.NoAction);
    }
}
