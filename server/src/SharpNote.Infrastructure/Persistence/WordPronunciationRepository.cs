using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Domain.Pronunciations;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class WordPronunciationRepository(SharpNoteDbContext dbContext) : IWordPronunciationRepository
{
    public Task<WordPronunciation?> FindByNormalizedWordAsync(string normalizedWord, CancellationToken cancellationToken) =>
        dbContext.WordPronunciations.SingleOrDefaultAsync(entry => entry.NormalizedWord == normalizedWord, cancellationToken);

    public async Task<IReadOnlyDictionary<string, WordPronunciation>> FindByNormalizedWordsAsync(
        IReadOnlyCollection<string> normalizedWords,
        CancellationToken cancellationToken
    )
    {
        if (normalizedWords.Count == 0)
        {
            return new Dictionary<string, WordPronunciation>(StringComparer.Ordinal);
        }

        var entries = await dbContext
            .WordPronunciations.AsNoTracking()
            .Where(entry => normalizedWords.Contains(entry.NormalizedWord))
            .ToListAsync(cancellationToken);

        return entries.ToDictionary(entry => entry.NormalizedWord, StringComparer.Ordinal);
    }

    public async Task<bool> TryConsumeDailyQuotaAsync(DateOnly dateUtc, int dailyLimit, CancellationToken cancellationToken)
    {
        if (dailyLimit <= 0)
        {
            return false;
        }

        var rows = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "PronunciationDailyUsages" ("DateUtc", "RequestCount")
            VALUES ({dateUtc}, 1)
            ON CONFLICT ("DateUtc") DO UPDATE
            SET "RequestCount" = "PronunciationDailyUsages"."RequestCount" + 1
            WHERE "PronunciationDailyUsages"."RequestCount" < {dailyLimit}
            """,
            cancellationToken
        );

        return rows > 0;
    }

    public void Add(WordPronunciation entry) => dbContext.WordPronunciations.Add(entry);
}
