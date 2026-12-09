using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class NotebookShareIndexNames
{
    public const string NotebookRecipient = "IX_NotebookShares_NotebookId_RecipientId";

    public const string NotebookIdentifier = "IX_NotebookShares_NotebookId_RecipientIdentifier";

    public const string RecipientGranted = "IX_NotebookShares_RecipientId_GrantedAtUtc";

    public const string PendingIdentifier = "IX_NotebookShares_Pending_RecipientIdentifier";
}

internal sealed class NotebookShareConfiguration : IEntityTypeConfiguration<NotebookShare>
{
    public void Configure(EntityTypeBuilder<NotebookShare> builder)
    {
        builder.ToTable("NotebookShares");

        builder.Property<long>("ClusterId").UseIdentityColumn();

        builder.HasKey(share => share.Id).IsClustered(false);

        builder.Property(share => share.Id).ValueGeneratedNever();

        builder.HasIndex("ClusterId").IsUnique().IsClustered();

        builder.Property(share => share.RecipientIdentifier)
            .HasMaxLength(NotebookShare.MaxRecipientIdentifierLength)
            .IsRequired();

        builder.Property(share => share.GrantedAtUtc).IsRequired();

        builder.Property(share => share.Role)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.HasIndex(share => new { share.NotebookId, share.RecipientIdentifier })
            .IsUnique()
            .HasDatabaseName(NotebookShareIndexNames.NotebookIdentifier);

        builder.HasIndex(share => new { share.NotebookId, share.RecipientId })
            .IsUnique()
            .HasFilter("[RecipientId] IS NOT NULL")
            .HasDatabaseName(NotebookShareIndexNames.NotebookRecipient);

        builder.HasIndex(share => new { share.RecipientId, share.GrantedAtUtc })
            .HasDatabaseName(NotebookShareIndexNames.RecipientGranted);

        builder.HasIndex(share => share.RecipientIdentifier)
            .HasFilter("[RecipientId] IS NULL")
            .HasDatabaseName(NotebookShareIndexNames.PendingIdentifier);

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
