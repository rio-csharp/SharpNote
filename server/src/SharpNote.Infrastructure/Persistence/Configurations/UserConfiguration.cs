using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class UserIndexNames
{
    public const string Email = "IX_Users_Email";

    public const string UserName = "IX_Users_UserName";
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");

        builder.Property<long>("ClusterId").UseIdentityColumn();

        builder.HasKey(user => user.Id).IsClustered(false);

        builder.Property(user => user.Id).ValueGeneratedNever();

        builder.HasIndex("ClusterId").IsUnique().IsClustered();

        builder.Property(user => user.UserName)
            .HasMaxLength(User.MaxUserNameLength)
            .IsRequired();

        builder.Property(user => user.Email)
            .HasMaxLength(User.MaxEmailLength)
            .IsRequired();

        builder.Property(user => user.DisplayName)
            .HasMaxLength(User.MaxDisplayNameLength)
            .IsRequired();

        builder.Property(user => user.PasswordHash)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(user => user.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(user => user.Email)
            .IsUnique()
            .HasDatabaseName(UserIndexNames.Email);

        builder.HasIndex(user => user.UserName)
            .IsUnique()
            .HasDatabaseName(UserIndexNames.UserName);
    }
}
