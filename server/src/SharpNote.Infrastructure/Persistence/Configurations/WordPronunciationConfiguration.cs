using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharpNote.Domain.Pronunciations;

namespace SharpNote.Infrastructure.Persistence.Configurations;

internal sealed class WordPronunciationConfiguration : IEntityTypeConfiguration<WordPronunciation>
{
    public void Configure(EntityTypeBuilder<WordPronunciation> builder)
    {
        builder.ToTable("WordPronunciations");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).ValueGeneratedNever();

        builder.Property(entry => entry.NormalizedWord).HasMaxLength(WordPronunciation.MaxWordLength).IsRequired();

        builder.Property(entry => entry.DisplayWord).HasMaxLength(WordPronunciation.MaxWordLength).IsRequired();

        builder.Property(entry => entry.Status).HasConversion<string>().HasMaxLength(16).IsRequired();

        builder.Property(entry => entry.Phonetic).HasMaxLength(WordPronunciation.MaxPhoneticLength);

        builder.Property(entry => entry.AudioStorageKey).HasMaxLength(WordPronunciation.MaxStorageKeyLength);

        builder.Property(entry => entry.ContentType).HasMaxLength(WordPronunciation.MaxContentTypeLength);

        builder.Property(entry => entry.Sha256).HasMaxLength(WordPronunciation.Sha256Length);

        builder.Property(entry => entry.Provider).HasMaxLength(WordPronunciation.MaxProviderLength).IsRequired();

        builder.Property(entry => entry.CreatedAtUtc).IsRequired();

        builder.Property(entry => entry.UpdatedAtUtc).IsRequired();

        builder.HasIndex(entry => entry.NormalizedWord).IsUnique();
    }
}

internal sealed class PronunciationDailyUsageConfiguration : IEntityTypeConfiguration<PronunciationDailyUsage>
{
    public void Configure(EntityTypeBuilder<PronunciationDailyUsage> builder)
    {
        builder.ToTable("PronunciationDailyUsages");

        builder.HasKey(entry => entry.DateUtc);

        builder.Property(entry => entry.RequestCount).IsRequired();
    }
}
