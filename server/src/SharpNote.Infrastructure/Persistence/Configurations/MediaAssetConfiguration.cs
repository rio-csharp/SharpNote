using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class MediaAssetConfiguration : IEntityTypeConfiguration<MediaAsset>
{
    public void Configure(EntityTypeBuilder<MediaAsset> builder)
    {
        builder.ToTable("MediaAssets");

        builder.HasKey(asset => asset.Id);

        builder.Property(asset => asset.Id).ValueGeneratedNever();

        builder.Property(asset => asset.OwnerUserId).IsRequired();

        builder.Property(asset => asset.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();

        builder.Property(asset => asset.StorageProvider).HasConversion<string>().HasMaxLength(16).IsRequired();

        builder.Property(asset => asset.StorageKey).HasMaxLength(MediaAsset.MaxStorageKeyLength).IsRequired();

        builder.Property(asset => asset.FileName).HasMaxLength(MediaAsset.MaxFileNameLength).IsRequired();

        builder.Property(asset => asset.ContentType).HasMaxLength(MediaAsset.MaxContentTypeLength).IsRequired();

        builder.Property(asset => asset.SizeBytes).IsRequired();

        builder.Property(asset => asset.Sha256).HasMaxLength(MediaAsset.Sha256Length).IsRequired();

        builder.Property(asset => asset.ExternalUrl).HasMaxLength(MediaAsset.MaxExternalUrlLength);

        builder.Property(asset => asset.CreatedAtUtc).IsRequired();

        builder.HasIndex(asset => asset.OwnerUserId);

        builder.HasIndex(asset => asset.NotebookId);

        builder.HasIndex(asset => new { asset.StorageProvider, asset.Sha256 });

        builder.HasIndex(asset => new { asset.StorageProvider, asset.StorageKey });

        builder.HasOne<User>().WithMany().HasForeignKey(asset => asset.OwnerUserId).OnDelete(DeleteBehavior.Cascade);
    }
}
