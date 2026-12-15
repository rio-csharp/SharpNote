using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Ai;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class AiSessionConfiguration : IEntityTypeConfiguration<AiSession>
{
    public void Configure(EntityTypeBuilder<AiSession> builder)
    {
        builder.ToTable("AiSessions");

        builder.HasKey(session => session.Id);

        builder.Property(session => session.Id).ValueGeneratedNever();

        builder.Property(session => session.UserId).IsRequired();

        builder.Property(session => session.NotebookId).IsRequired();

        builder.Property(session => session.Title).HasMaxLength(AiSession.MaxTitleLength).IsRequired();

        builder.Property(session => session.LastInputTokens).IsRequired();

        builder.Property(session => session.HasReportedContext).IsRequired();

        builder.Property(session => session.LastReportedMode).HasMaxLength(16);

        builder.Property(session => session.CreatedAtUtc).IsRequired();

        builder.Property(session => session.UpdatedAtUtc).IsRequired();

        builder.Property<uint>("xmin").IsRowVersion();

        builder
            .HasIndex(session => new
            {
                session.UserId,
                session.NotebookId,
                session.UpdatedAtUtc,
            })
            .HasDatabaseName("IX_AiSessions_UserId_NotebookId_UpdatedAtUtc");

        builder.HasOne<User>().WithMany().HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Notebook>().WithMany().HasForeignKey(session => session.NotebookId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<AiSession>().WithMany().HasForeignKey(session => session.CompactedFromSessionId).OnDelete(DeleteBehavior.SetNull);
    }
}
