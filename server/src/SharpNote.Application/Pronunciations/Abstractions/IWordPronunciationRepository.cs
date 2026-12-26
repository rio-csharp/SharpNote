using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Pronunciations.Abstractions;

public interface IWordPronunciationRepository
{
    Task<WordPronunciation?> FindByNormalizedWordAsync(string normalizedWord, CancellationToken cancellationToken);

    Task<bool> TryConsumeDailyQuotaAsync(DateOnly dateUtc, int dailyLimit, CancellationToken cancellationToken);

    void Add(WordPronunciation entry);
}
