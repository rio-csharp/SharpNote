using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class NotebookShareIndexNames
{
    public const string NotebookRecipient = "IX_NotebookShares_NotebookId_RecipientId";

    public const string RecipientGranted = "IX_NotebookShares_RecipientId_GrantedAtUtc";
}

internal sealed class NotebookShareConfiguration : IEntityTypeConfiguration<NotebookShare>
{
    public void Configure(EntityTypeBuilder<NotebookShare> builder)
    {
        builder.ToTable("NotebookShares");

        builder.HasKey(share => share.Id);

        builder.Property(share => share.GrantedAtUtc).IsRequired();

        builder.Property(share => share.Role)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.HasIndex(share => new { share.NotebookId, share.RecipientId })
            .IsUnique()
            .HasDatabaseName(NotebookShareIndexNames.NotebookRecipient);

        builder.HasIndex(share => new { share.RecipientId, share.GrantedAtUtc })
            .HasDatabaseName(NotebookShareIndexNames.RecipientGranted);

        builder.HasOne<Notebook>()
            .WithMany()
            .HasForeignKey(share => share.NotebookId)
            .OnDelete(DeleteBehavior.Cascade);

        // A second cascade path from Users would make SQL Server reject the schema, so the recipient link
        // does not cascade. Closing an account must remove its shares first, which no flow does today.
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(share => share.RecipientId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
