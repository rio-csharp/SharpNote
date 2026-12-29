using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.GetWordPronunciations;

public sealed class GetWordPronunciationsQueryHandler(WordPronunciationResolver resolver)
    : IQueryHandler<GetWordPronunciationsQuery, Result<WordPronunciationsBatchResponse>>
{
    public async Task<Result<WordPronunciationsBatchResponse>> Handle(
        GetWordPronunciationsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (request.Words is null || request.Words.Count == 0)
        {
            return PronunciationErrors.EmptyBatch();
        }

        var deduplicated = new List<string>(Math.Min(request.Words.Count, GetWordPronunciationsQuery.MaxBatchSize));
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rawWord in request.Words)
        {
            var key = PronunciationWordNormalizer.TryNormalize(rawWord, out var normalized)
                ? $"w:{normalized}"
                : $"i:{(rawWord ?? string.Empty).Trim()}";

            if (!seen.Add(key))
            {
                continue;
            }

            if (deduplicated.Count >= GetWordPronunciationsQuery.MaxBatchSize)
            {
                return PronunciationErrors.BatchLimitExceeded(GetWordPronunciationsQuery.MaxBatchSize);
            }

            deduplicated.Add(rawWord ?? string.Empty);
        }

        var items = new List<WordPronunciationBatchItem>(deduplicated.Count);

        foreach (var word in deduplicated)
        {
            var result = await resolver.ResolveAsync(word, cancellationToken);
            if (result.Error is { } error)
            {
                items.Add(new WordPronunciationBatchItem(word, null, error.Code, error.Message));
                continue;
            }

            items.Add(
                new WordPronunciationBatchItem(
                    word,
                    PronunciationResponseMapper.ToResponse(result.Value!, request.IncludeDefinitions),
                    null,
                    null
                )
            );
        }

        return Result.Success(new WordPronunciationsBatchResponse(items));
    }
}
