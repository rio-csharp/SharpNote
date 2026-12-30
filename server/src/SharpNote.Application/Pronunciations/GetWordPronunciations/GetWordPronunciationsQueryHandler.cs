using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Pronunciations.GetWordPronunciations;

public sealed class GetWordPronunciationsQueryHandler(
    IWordPronunciationRepository repository,
    WordPronunciationResolver resolver,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider
) : IQueryHandler<GetWordPronunciationsQuery, Result<WordPronunciationsBatchResponse>>
{
    public const int MaxConcurrency = 4;

    public async Task<Result<WordPronunciationsBatchResponse>> Handle(
        GetWordPronunciationsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (request.Words is null || request.Words.Count == 0)
        {
            return PronunciationErrors.EmptyBatch();
        }

        var deduplicated = new List<(string RawWord, string? NormalizedWord)>(
            Math.Min(request.Words.Count, GetWordPronunciationsQuery.MaxBatchSize)
        );
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rawWord in request.Words)
        {
            var isValid = PronunciationWordNormalizer.TryNormalize(rawWord, out var normalized);
            var key = isValid ? $"w:{normalized}" : $"i:{(rawWord ?? string.Empty).Trim()}";

            if (!seen.Add(key))
            {
                continue;
            }

            if (deduplicated.Count >= GetWordPronunciationsQuery.MaxBatchSize)
            {
                return PronunciationErrors.BatchLimitExceeded(GetWordPronunciationsQuery.MaxBatchSize);
            }

            deduplicated.Add((rawWord ?? string.Empty, isValid ? normalized : null));
        }

        var items = new WordPronunciationBatchItem[deduplicated.Count];

        if (deduplicated.Count == 1)
        {
            var result = await resolver.ResolveAsync(deduplicated[0].RawWord, cancellationToken);
            items[0] = ToBatchItem(deduplicated[0].RawWord, result, request.IncludeDefinitions);
            return Result.Success(new WordPronunciationsBatchResponse(items));
        }

        var validNormalizedWords = deduplicated
            .Where(entry => entry.NormalizedWord is not null)
            .Select(entry => entry.NormalizedWord!)
            .ToArray();

        var cached =
            validNormalizedWords.Length > 0
                ? await repository.FindByNormalizedWordsAsync(validNormalizedWords, cancellationToken)
                : new Dictionary<string, WordPronunciation>(StringComparer.Ordinal);

        var now = timeProvider.GetUtcNow();
        var misses = new List<(int Index, string RawWord)>();

        for (var i = 0; i < deduplicated.Count; i++)
        {
            var (rawWord, normalizedWord) = deduplicated[i];
            if (normalizedWord is null)
            {
                items[i] = ToBatchItem(rawWord, PronunciationErrors.InvalidWord(), request.IncludeDefinitions);
                continue;
            }

            if (
                cached.TryGetValue(normalizedWord, out var existing)
                && resolver.TryResolveCached(existing, normalizedWord, now) is { } cachedResult
            )
            {
                items[i] = ToBatchItem(rawWord, cachedResult, request.IncludeDefinitions);
                continue;
            }

            misses.Add((i, rawWord));
        }

        if (misses.Count == 1)
        {
            var miss = misses[0];
            var result = await resolver.ResolveAsync(miss.RawWord, cancellationToken);
            items[miss.Index] = ToBatchItem(miss.RawWord, result, request.IncludeDefinitions);
            return Result.Success(new WordPronunciationsBatchResponse(items));
        }

        if (misses.Count > 1)
        {
            await Parallel.ForEachAsync(
                misses,
                new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrency, CancellationToken = cancellationToken },
                async (miss, ct) =>
                {
                    items[miss.Index] = await ResolveInNewScopeAsync(miss.RawWord, request.IncludeDefinitions, ct);
                }
            );
        }

        return Result.Success(new WordPronunciationsBatchResponse(items));
    }

    private async Task<WordPronunciationBatchItem> ResolveInNewScopeAsync(
        string word,
        bool includeDefinitions,
        CancellationToken cancellationToken
    )
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var scopedResolver = scope.ServiceProvider.GetRequiredService<WordPronunciationResolver>();
        var result = await scopedResolver.ResolveAsync(word, cancellationToken);
        return ToBatchItem(word, result, includeDefinitions);
    }

    private static WordPronunciationBatchItem ToBatchItem(string word, Result<WordPronunciation> result, bool includeDefinitions) =>
        result.Error is { } error
            ? new WordPronunciationBatchItem(word, null, error.Code, error.Message)
            : new WordPronunciationBatchItem(word, PronunciationResponseMapper.ToResponse(result.Value!, includeDefinitions), null, null);
}
