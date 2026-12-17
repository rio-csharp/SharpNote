using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Security;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class UserVaultConfiguration : IEntityTypeConfiguration<UserVault>
{
    public void Configure(EntityTypeBuilder<UserVault> builder)
    {
        builder.ToTable("UserVaults");

        builder.HasKey(vault => vault.Id);

        builder.Property(vault => vault.Id).ValueGeneratedNever();

        builder.Property(vault => vault.UserId).IsRequired();

        builder.Property(vault => vault.SaltBase64).HasMaxLength(UserVault.MaxSaltLength).IsRequired();

        builder.Property(vault => vault.Iterations).IsRequired();

        builder.Property(vault => vault.KeyVerifierCiphertext).HasMaxLength(UserVault.MaxVerifierLength).IsRequired();

        builder.Property(vault => vault.CreatedAtUtc).IsRequired();

        builder.Property(vault => vault.UpdatedAtUtc).IsRequired();

        builder.HasIndex(vault => vault.UserId).IsUnique();

        builder.HasOne<User>().WithOne().HasForeignKey<UserVault>(vault => vault.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
