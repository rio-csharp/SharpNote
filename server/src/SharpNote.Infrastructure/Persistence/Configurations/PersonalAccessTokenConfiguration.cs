using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class PersonalAccessTokenConfiguration : IEntityTypeConfiguration<PersonalAccessToken>
{
    public void Configure(EntityTypeBuilder<PersonalAccessToken> builder)
    {
        builder.ToTable("PersonalAccessTokens");

        builder.HasKey(token => token.Id);

        builder.Property(token => token.Id).ValueGeneratedNever();

        builder.Property(token => token.Name).HasMaxLength(PersonalAccessToken.MaxNameLength).IsRequired();

        builder.Property(token => token.TokenPrefix).HasMaxLength(PersonalAccessToken.MaxPrefixLength).IsRequired();

        builder.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();

        builder.Property(token => token.Scope).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.Property(token => token.CreatedAtUtc).IsRequired();

        builder.HasIndex(token => token.TokenHash).IsUnique();

        builder.HasIndex(token => token.UserId);

        builder.HasOne<User>().WithMany().HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
