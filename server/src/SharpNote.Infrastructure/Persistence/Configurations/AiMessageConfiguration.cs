using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Ai;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class AiMessageConfiguration : IEntityTypeConfiguration<AiMessage>
{
    public void Configure(EntityTypeBuilder<AiMessage> builder)
    {
        builder.ToTable("AiMessages");

        builder.HasKey(message => message.Id);

        builder.Property(message => message.Id).ValueGeneratedNever();

        builder.Property(message => message.SessionId).IsRequired();

        builder.Property(message => message.Sequence).IsRequired();

        builder.Property(message => message.Role).HasMaxLength(16).IsRequired();

        builder.Property(message => message.Kind).HasMaxLength(16).IsRequired();

        builder.Property(message => message.Content).IsRequired();

        builder.Property(message => message.ToolCallId).HasMaxLength(128);

        builder.Property(message => message.ToolName).HasMaxLength(128);

        builder.Property(message => message.ReasoningContent);

        builder.Property(message => message.ReasoningProtectedData);

        builder.Property(message => message.CreatedAtUtc).IsRequired();

        builder
            .HasIndex(message => new { message.SessionId, message.Sequence })
            .IsUnique()
            .HasDatabaseName("IX_AiMessages_SessionId_Sequence");

        builder.HasOne<AiSession>().WithMany().HasForeignKey(message => message.SessionId).OnDelete(DeleteBehavior.Cascade);
    }
}
