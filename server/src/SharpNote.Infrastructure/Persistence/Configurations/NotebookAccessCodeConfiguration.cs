using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class NotebookAccessCodeConfiguration : IEntityTypeConfiguration<NotebookAccessCode>
{
    public void Configure(EntityTypeBuilder<NotebookAccessCode> builder)
    {
        builder.ToTable("NotebookAccessCodes");

        builder.HasKey(accessCode => accessCode.NotebookId);

        builder.Property(accessCode => accessCode.NotebookId).ValueGeneratedNever();

        builder.Property(accessCode => accessCode.ProtectedCode).HasColumnType("text").IsRequired();

        builder.Property(accessCode => accessCode.CreatedAtUtc).IsRequired();

        builder.Property(accessCode => accessCode.UpdatedAtUtc).IsRequired();

        builder.HasOne<Notebook>().WithMany().HasForeignKey(accessCode => accessCode.NotebookId).OnDelete(DeleteBehavior.Cascade);
    }
}
