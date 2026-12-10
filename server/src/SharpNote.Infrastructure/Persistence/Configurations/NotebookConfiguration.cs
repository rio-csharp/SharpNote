using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class NotebookIndexNames
{
    public const string OwnerSlug = "IX_Notebooks_OwnerId_Slug";

    public const string Trash = "IX_Notebooks_OwnerId_TrashedAtUtc";

    public const string Catalog = "IX_Notebooks_Visibility_TrashedAtUtc_UpdatedAtUtc";

    public const string TitleTrgm = "IX_Notebooks_Title_Trgm";

    public const string DescriptionTrgm = "IX_Notebooks_Description_Trgm";
}

internal sealed class NotebookConfiguration : IEntityTypeConfiguration<Notebook>
{
    public void Configure(EntityTypeBuilder<Notebook> builder)
    {
        builder.ToTable("Notebooks");

        builder.HasKey(notebook => notebook.Id);

        builder.Property(notebook => notebook.Id).ValueGeneratedNever();

        builder.Property(notebook => notebook.OwnerId).IsRequired();

        builder.Property(notebook => notebook.Slug).HasMaxLength(NotebookSlug.MaxLength).IsRequired();

        builder.Property(notebook => notebook.Title).HasMaxLength(Notebook.MaxTitleLength).IsRequired();

        builder.Property(notebook => notebook.Description).HasMaxLength(Notebook.MaxDescriptionLength);

        builder.Property(notebook => notebook.Visibility).HasConversion<string>().HasMaxLength(16).IsRequired();

        builder.Property(notebook => notebook.CreatedAtUtc).IsRequired();

        builder.Property(notebook => notebook.UpdatedAtUtc).IsRequired();

        // A rowversion makes every lifecycle race a conflict instead of a last-writer-wins overwrite.
        builder.Property<uint>("xmin").IsRowVersion();

        // Trashed notebooks keep their row, so the slug stays reserved until the notebook is purged.
        builder.HasIndex(notebook => new { notebook.OwnerId, notebook.Slug }).IsUnique().HasDatabaseName(NotebookIndexNames.OwnerSlug);

        builder.HasIndex(notebook => new { notebook.OwnerId, notebook.TrashedAtUtc }).HasDatabaseName(NotebookIndexNames.Trash);

        builder
            .HasIndex(notebook => new
            {
                notebook.Visibility,
                notebook.TrashedAtUtc,
                notebook.UpdatedAtUtc,
            })
            .HasDatabaseName(NotebookIndexNames.Catalog);

        builder
            .HasIndex(notebook => notebook.Title)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasDatabaseName(NotebookIndexNames.TitleTrgm);

        builder
            .HasIndex(notebook => notebook.Description)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasDatabaseName(NotebookIndexNames.DescriptionTrgm);

        builder.HasOne<User>().WithMany().HasForeignKey(notebook => notebook.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}
