using System.Security.Cryptography;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Pronunciations;

public sealed class WordPronunciationResolver(
    IWordPronunciationRepository repository,
    IPronunciationProvider provider,
    IMediaStorage mediaStorage,
    IUnitOfWork unitOfWork,
    PronunciationOptions options,
    TimeProvider timeProvider
)
{
    private const int LockStripeCount = 256;
    private static readonly SemaphoreSlim[] WordLockStripes = Enumerable
        .Range(0, LockStripeCount)
        .Select(_ => new SemaphoreSlim(1, 1))
        .ToArray();
    private static readonly SemaphoreSlim DailyUsageLock = new(1, 1);

    private static SemaphoreSlim GetWordLock(string normalizedWord)
    {
        var index = (uint)StringComparer.Ordinal.GetHashCode(normalizedWord) % LockStripeCount;
        return WordLockStripes[index];
    }

    public Task<Result<WordPronunciation>> ResolveAsync(string rawWord, CancellationToken cancellationToken) =>
        ResolveInternalAsync(rawWord, bypassAvailableCache: false, cancellationToken);

    public Task<Result<WordPronunciation>> RefetchAsync(string rawWord, CancellationToken cancellationToken) =>
        ResolveInternalAsync(rawWord, bypassAvailableCache: true, cancellationToken);

    private async Task<Result<WordPronunciation>> ResolveInternalAsync(
        string rawWord,
        bool bypassAvailableCache,
        CancellationToken cancellationToken
    )
    {
        if (!PronunciationWordNormalizer.TryNormalize(rawWord, out var normalized))
        {
            return PronunciationErrors.InvalidWord();
        }

        var now = timeProvider.GetUtcNow();
        var existing = await repository.FindByNormalizedWordAsync(normalized, cancellationToken);
        if (!bypassAvailableCache && TryReturnExisting(existing, normalized, now) is { } fastResult)
        {
            return fastResult;
        }

        var wordLock = GetWordLock(normalized);
        await wordLock.WaitAsync(cancellationToken);
        try
        {
            now = timeProvider.GetUtcNow();
            existing = await repository.FindByNormalizedWordAsync(normalized, cancellationToken);
            if (!bypassAvailableCache && TryReturnExisting(existing, normalized, now) is { } lockedResult)
            {
                return lockedResult;
            }

            if (!options.Enabled)
            {
                return PronunciationErrors.Disabled();
            }

            var todayUtc = DateOnly.FromDateTime(now.UtcDateTime);
            await DailyUsageLock.WaitAsync(cancellationToken);
            try
            {
                var usage = await repository.FindDailyUsageAsync(todayUtc, cancellationToken);
                if (usage is not null && usage.RequestCount >= options.DailyLimit)
                {
                    return PronunciationErrors.DailyLimitReached();
                }

                if (usage is null)
                {
                    repository.AddDailyUsage(PronunciationDailyUsage.Create(todayUtc, 1));
                }
                else
                {
                    usage.Increment();
                }

                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            finally
            {
                DailyUsageLock.Release();
            }

            var lookup = await provider.LookupAsync(normalized, cancellationToken);
            if (lookup.UpstreamFailed)
            {
                return PronunciationErrors.UpstreamFailed();
            }

            if (!lookup.Found || lookup.AudioBytes is null || lookup.AudioBytes.Length == 0)
            {
                if (existing is null)
                {
                    repository.Add(WordPronunciation.CreateNotFound(normalized, provider.Name, now, lookup.RawPayloadJson));
                }
                else
                {
                    existing.TouchNotFound(provider.Name, now, lookup.RawPayloadJson);
                }

                await unitOfWork.SaveChangesAsync(cancellationToken);
                return PronunciationErrors.NotFound(normalized);
            }

            var contentType = string.IsNullOrWhiteSpace(lookup.ContentType) ? "audio/mpeg" : lookup.ContentType;
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(lookup.AudioBytes));
            var storageKey = $"pronunciations/{sha256[..2]}/{sha256}.mp3";
            if (!await mediaStorage.ExistsAsync(storageKey, cancellationToken))
            {
                using var ms = new MemoryStream(lookup.AudioBytes, writable: false);
                await mediaStorage.SaveAsync(storageKey, ms, contentType, cancellationToken);
            }

            var displayWord = string.IsNullOrWhiteSpace(lookup.DisplayWord) ? normalized : lookup.DisplayWord.Trim();
            if (displayWord.Length > WordPronunciation.MaxWordLength)
            {
                displayWord = displayWord[..WordPronunciation.MaxWordLength];
            }

            var phonetic = string.IsNullOrWhiteSpace(lookup.Phonetic) ? null : lookup.Phonetic.Trim();
            if (phonetic is not null && phonetic.Length > WordPronunciation.MaxPhoneticLength)
            {
                phonetic = phonetic[..WordPronunciation.MaxPhoneticLength];
            }

            WordPronunciation persisted;
            if (existing is null)
            {
                persisted = WordPronunciation.CreateAvailable(
                    normalized,
                    displayWord,
                    phonetic,
                    storageKey,
                    contentType,
                    lookup.AudioBytes.Length,
                    sha256,
                    provider.Name,
                    now,
                    lookup.RawPayloadJson
                );
                repository.Add(persisted);
            }
            else
            {
                existing.MarkAvailable(
                    displayWord,
                    phonetic,
                    storageKey,
                    contentType,
                    lookup.AudioBytes.Length,
                    sha256,
                    provider.Name,
                    now,
                    lookup.RawPayloadJson
                );
                persisted = existing;
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success(persisted);
        }
        finally
        {
            wordLock.Release();
        }
    }

    private Result<WordPronunciation>? TryReturnExisting(WordPronunciation? existing, string normalized, DateTimeOffset now)
    {
        if (existing is null)
        {
            return null;
        }

        if (existing.Status == WordPronunciationStatus.Available && !string.IsNullOrWhiteSpace(existing.AudioStorageKey))
        {
            return Result.Success(existing);
        }

        if (
            existing.Status == WordPronunciationStatus.NotFound
            && now - existing.UpdatedAtUtc < TimeSpan.FromDays(options.NotFoundCacheDays)
        )
        {
            return PronunciationErrors.NotFound(normalized);
        }

        return null;
    }
}
