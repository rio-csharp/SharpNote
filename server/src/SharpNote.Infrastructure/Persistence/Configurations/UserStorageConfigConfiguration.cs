using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class UserStorageConfigConfiguration : IEntityTypeConfiguration<UserStorageConfig>
{
    public void Configure(EntityTypeBuilder<UserStorageConfig> builder)
    {
        builder.ToTable("UserStorageConfigs");

        builder.HasKey(config => config.Id);

        builder.Property(config => config.Id).ValueGeneratedNever();

        builder.Property(config => config.UserId).IsRequired();

        builder.Property(config => config.Enabled).IsRequired();

        builder.Property(config => config.Endpoint).HasMaxLength(UserStorageConfig.MaxEndpointLength).IsRequired();

        builder.Property(config => config.Region).HasMaxLength(UserStorageConfig.MaxRegionLength).IsRequired();

        builder.Property(config => config.Bucket).HasMaxLength(UserStorageConfig.MaxBucketLength).IsRequired();

        builder.Property(config => config.AccessKeyId).HasMaxLength(UserStorageConfig.MaxAccessKeyLength).IsRequired();

        builder.Property(config => config.EncryptedSecretAccessKey).HasMaxLength(UserStorageConfig.MaxEncryptedSecretLength).IsRequired();

        builder.Property(config => config.PublicBaseUrl).HasMaxLength(UserStorageConfig.MaxPublicBaseUrlLength);

        builder.Property(config => config.ForcePathStyle).IsRequired();

        builder.Property(config => config.UpdatedAtUtc).IsRequired();

        builder.HasIndex(config => config.UserId).IsUnique();

        builder.HasOne<User>().WithOne().HasForeignKey<UserStorageConfig>(config => config.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
