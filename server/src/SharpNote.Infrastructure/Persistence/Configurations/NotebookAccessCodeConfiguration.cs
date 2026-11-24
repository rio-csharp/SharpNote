using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class NotebookAccessCodeIndexNames
{
    public const string Notebook = "IX_NotebookAccessCodes_NotebookId";
}

internal sealed class NotebookAccessCodeConfiguration : IEntityTypeConfiguration<NotebookAccessCode>
{
    public void Configure(EntityTypeBuilder<NotebookAccessCode> builder)
    {
        builder.ToTable("NotebookAccessCodes");

        builder.HasKey(accessCode => accessCode.Id);

        builder.Property(accessCode => accessCode.CodeHash)
            .HasMaxLength(NotebookAccessCode.CodeHashLength)
            .IsRequired();

        builder.Property(accessCode => accessCode.Enabled).IsRequired();

        builder.Property(accessCode => accessCode.CreatedAtUtc).IsRequired();

        builder.Property(accessCode => accessCode.UpdatedAtUtc).IsRequired();

        // One live code per notebook: rotating replaces the hash in place.
        builder.HasIndex(accessCode => accessCode.NotebookId)
            .IsUnique()
            .HasDatabaseName(NotebookAccessCodeIndexNames.Notebook);

        builder.HasOne<Notebook>()
            .WithMany()
            .HasForeignKey(accessCode => accessCode.NotebookId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
