using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");

        builder.Property<long>("ClusterId").UseIdentityColumn();

        builder.HasKey(token => token.Id).IsClustered(false);

        builder.Property(token => token.Id).ValueGeneratedNever();

        builder.HasIndex("ClusterId").IsUnique().IsClustered();

        builder.Property(token => token.TokenHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(token => token.CreatedAtUtc).IsRequired();

        builder.Property(token => token.FamilyId).IsRequired();

        builder.Property(token => token.RevokedReason)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(token => token.ExpiresAtUtc).IsRequired();

        builder.HasIndex(token => token.TokenHash).IsUnique();

        builder.HasIndex(token => token.UserId);

        builder.HasIndex(token => token.FamilyId);

        builder.HasIndex(token => token.ExpiresAtUtc);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
