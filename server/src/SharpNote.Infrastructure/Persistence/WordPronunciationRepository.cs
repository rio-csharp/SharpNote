using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Domain.Pronunciations;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class WordPronunciationRepository(SharpNoteDbContext dbContext) : IWordPronunciationRepository
{
    public Task<WordPronunciation?> FindByNormalizedWordAsync(string normalizedWord, CancellationToken cancellationToken) =>
        dbContext.WordPronunciations.SingleOrDefaultAsync(entry => entry.NormalizedWord == normalizedWord, cancellationToken);

    public Task<PronunciationDailyUsage?> FindDailyUsageAsync(DateOnly dateUtc, CancellationToken cancellationToken) =>
        dbContext.PronunciationDailyUsages.SingleOrDefaultAsync(entry => entry.DateUtc == dateUtc, cancellationToken);

    public void Add(WordPronunciation entry) => dbContext.WordPronunciations.Add(entry);

    public void AddDailyUsage(PronunciationDailyUsage usage) => dbContext.PronunciationDailyUsages.Add(usage);
}
