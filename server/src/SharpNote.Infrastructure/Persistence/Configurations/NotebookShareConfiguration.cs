using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal static class NotebookShareIndexNames
{
    public const string RecipientGranted = "IX_NotebookShares_RecipientId_GrantedAtUtc_NotebookId";
}

internal sealed class NotebookShareConfiguration : IEntityTypeConfiguration<NotebookShare>
{
    public void Configure(EntityTypeBuilder<NotebookShare> builder)
    {
        builder.ToTable("NotebookShares");

        builder.HasKey(share => new { share.NotebookId, share.RecipientId });

        builder.Property(share => share.NotebookId).IsRequired();

        builder.Property(share => share.RecipientId).IsRequired();

        builder.Property(share => share.GrantedAtUtc).IsRequired();

        builder
            .HasIndex(share => new
            {
                share.RecipientId,
                share.GrantedAtUtc,
                share.NotebookId,
            })
            .IsDescending(false, true, true)
            .HasDatabaseName(NotebookShareIndexNames.RecipientGranted);

        builder.HasOne<Notebook>().WithMany().HasForeignKey(share => share.NotebookId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>().WithMany().HasForeignKey(share => share.RecipientId).OnDelete(DeleteBehavior.NoAction);
    }
}
