using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class NotebookIndexNames
{
    public const string OwnerLowerTitle = "IX_Notebooks_OwnerId_LowerTitle";

    public const string OwnerSlug = "IX_Notebooks_OwnerId_Slug";

    public const string PublicUpdated = "IX_Notebooks_Public_UpdatedAtUtc_Id";
}

internal sealed class NotebookConfiguration : IEntityTypeConfiguration<Notebook>
{
    public void Configure(EntityTypeBuilder<Notebook> builder)
    {
        builder.ToTable("Notebooks");

        builder.HasKey(notebook => notebook.Id);

        builder.Property(notebook => notebook.Id).ValueGeneratedNever();

        builder.Property(notebook => notebook.OwnerId).IsRequired();

        builder.Property(notebook => notebook.Title).HasMaxLength(Notebook.MaxTitleLength).IsRequired();

        builder.Property(notebook => notebook.Slug).HasMaxLength(NotebookSlug.MaxLength).IsRequired();

        builder.Property(notebook => notebook.Description).HasMaxLength(Notebook.MaxDescriptionLength);

        builder.Property(notebook => notebook.Icon).HasColumnType("text");

        builder
            .Property(notebook => notebook.Visibility)
            .HasConversion<string>()
            .HasMaxLength(16)
            .HasDefaultValue(NotebookVisibility.Private)
            .IsRequired();

        builder.Property(notebook => notebook.IsPinned).HasDefaultValue(false).IsRequired();

        builder.Property(notebook => notebook.CreatedAtUtc).IsRequired();

        builder.Property(notebook => notebook.UpdatedAtUtc).IsRequired();

        builder.Property<uint>("xmin").IsRowVersion();

        // Trashed notebooks stay in the table, so titles and slugs remain reserved until permanent deletion.
        // IX_Notebooks_OwnerId_LowerTitle on ("OwnerId", lower("Title")) is maintained via raw SQL in migrations.
        builder.HasIndex(notebook => new { notebook.OwnerId, notebook.Slug }).IsUnique().HasDatabaseName(NotebookIndexNames.OwnerSlug);

        builder
            .HasIndex(notebook => new { notebook.UpdatedAtUtc, notebook.Id })
            .IsDescending(true, true)
            .HasFilter("\"Visibility\" = 'Public' AND \"TrashedAtUtc\" IS NULL")
            .HasDatabaseName(NotebookIndexNames.PublicUpdated);

        builder.HasOne<User>().WithMany().HasForeignKey(notebook => notebook.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}
