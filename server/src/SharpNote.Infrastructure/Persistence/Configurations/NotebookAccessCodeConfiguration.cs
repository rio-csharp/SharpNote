using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;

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

        builder.Property<long>("ClusterId").UseIdentityColumn();

        builder.HasKey(accessCode => accessCode.Id).IsClustered(false);

        builder.Property(accessCode => accessCode.Id).ValueGeneratedNever();

        builder.HasIndex("ClusterId").IsUnique().IsClustered();

        builder.Property(accessCode => accessCode.ProtectedCode)
            .HasColumnName("Code")
            .HasMaxLength(AccessCodeProtector.MaxProtectedLength)
            .IsRequired();

        builder.Property(accessCode => accessCode.Enabled).IsRequired();

        builder.Property(accessCode => accessCode.CreatedAtUtc).IsRequired();

        builder.Property(accessCode => accessCode.UpdatedAtUtc).IsRequired();

        builder.Property<byte[]>("RowVersion").IsRowVersion();

        // One live code per notebook: rotating replaces the code in place.
        builder.HasIndex(accessCode => accessCode.NotebookId)
            .IsUnique()
            .HasDatabaseName(NotebookAccessCodeIndexNames.Notebook);

        builder.HasOne<Notebook>()
            .WithMany()
            .HasForeignKey(accessCode => accessCode.NotebookId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
