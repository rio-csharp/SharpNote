using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class PendingMediaDeletionConfiguration : IEntityTypeConfiguration<PendingMediaDeletion>
{
    public void Configure(EntityTypeBuilder<PendingMediaDeletion> builder)
    {
        builder.ToTable("PendingMediaDeletions");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).ValueGeneratedNever();

        builder.Property(entry => entry.StorageKey).HasMaxLength(PendingMediaDeletion.MaxStorageKeyLength).IsRequired();

        builder.Property(entry => entry.CreatedAtUtc).IsRequired();

        builder.Property(entry => entry.Attempts).IsRequired();

        builder.Property(entry => entry.NextAttemptAtUtc).IsRequired();

        builder.HasIndex(entry => entry.NextAttemptAtUtc);
    }
}
