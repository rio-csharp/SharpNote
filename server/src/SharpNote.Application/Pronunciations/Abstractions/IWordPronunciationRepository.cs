using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Pronunciations.Abstractions;

public interface IWordPronunciationRepository
{
    Task<WordPronunciation?> FindByNormalizedWordAsync(string normalizedWord, CancellationToken cancellationToken);

    Task<PronunciationDailyUsage?> FindDailyUsageAsync(DateOnly dateUtc, CancellationToken cancellationToken);

    void Add(WordPronunciation entry);

    void AddDailyUsage(PronunciationDailyUsage usage);
}
