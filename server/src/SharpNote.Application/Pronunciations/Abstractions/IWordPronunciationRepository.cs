using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Pronunciations.Abstractions;

public interface IWordPronunciationRepository
{
    Task<WordPronunciation?> FindByNormalizedWordAsync(string normalizedWord, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, WordPronunciation>> FindByNormalizedWordsAsync(
        IReadOnlyCollection<string> normalizedWords,
        CancellationToken cancellationToken
    );

    Task<bool> TryConsumeDailyQuotaAsync(DateOnly dateUtc, int dailyLimit, CancellationToken cancellationToken);

    void Add(WordPronunciation entry);
}
