using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class OAuthClientConfiguration : IEntityTypeConfiguration<OAuthClient>
{
    public void Configure(EntityTypeBuilder<OAuthClient> builder)
    {
        builder.ToTable("OAuthClients");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.ClientId).HasMaxLength(OAuthClient.MaxClientIdLength).IsRequired();
        builder.Property(c => c.ClientName).HasMaxLength(OAuthClient.MaxClientNameLength).IsRequired();
        builder.Property(c => c.RedirectUrisJson).IsRequired();
        builder.Property(c => c.CreatedAtUtc).IsRequired();

        builder.HasIndex(c => c.ClientId).IsUnique();
    }
}

internal sealed class OAuthAuthorizationCodeConfiguration : IEntityTypeConfiguration<OAuthAuthorizationCode>
{
    public void Configure(EntityTypeBuilder<OAuthAuthorizationCode> builder)
    {
        builder.ToTable("OAuthAuthorizationCodes");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.CodeHash).HasMaxLength(64).IsRequired();
        builder.Property(c => c.ClientId).HasMaxLength(OAuthAuthorizationCode.MaxClientIdLength).IsRequired();
        builder.Property(c => c.ClientName).HasMaxLength(OAuthAuthorizationCode.MaxClientNameLength).IsRequired();
        builder.Property(c => c.RedirectUri).HasMaxLength(OAuthAuthorizationCode.MaxRedirectUriLength).IsRequired();
        builder.Property(c => c.Scope).HasMaxLength(OAuthAuthorizationCode.MaxScopeLength).IsRequired();
        builder.Property(c => c.Resource).HasMaxLength(OAuthAuthorizationCode.MaxResourceLength).IsRequired();
        builder.Property(c => c.CodeChallenge).HasMaxLength(OAuthAuthorizationCode.MaxCodeChallengeLength).IsRequired();
        builder.Property(c => c.CreatedAtUtc).IsRequired();
        builder.Property(c => c.ExpiresAtUtc).IsRequired();

        builder.HasIndex(c => c.CodeHash).IsUnique();
        builder.HasIndex(c => c.ExpiresAtUtc);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class OAuthRefreshTokenConfiguration : IEntityTypeConfiguration<OAuthRefreshToken>
{
    public void Configure(EntityTypeBuilder<OAuthRefreshToken> builder)
    {
        builder.ToTable("OAuthRefreshTokens");

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.FamilyId).IsRequired();
        builder.Property(t => t.ClientId).HasMaxLength(OAuthAuthorizationCode.MaxClientIdLength).IsRequired();
        builder.Property(t => t.ClientName).HasMaxLength(OAuthAuthorizationCode.MaxClientNameLength).IsRequired();
        builder.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(t => t.Scope).HasMaxLength(OAuthAuthorizationCode.MaxScopeLength).IsRequired();
        builder.Property(t => t.Resource).HasMaxLength(OAuthAuthorizationCode.MaxResourceLength).IsRequired();
        builder.Property(t => t.CreatedAtUtc).IsRequired();
        builder.Property(t => t.ExpiresAtUtc).IsRequired();

        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.UserId);
        builder.HasIndex(t => t.FamilyId);
        builder.HasIndex(t => t.ExpiresAtUtc);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
