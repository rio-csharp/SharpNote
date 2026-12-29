using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.GetWordPronunciations;

public sealed record GetWordPronunciationsQuery(IReadOnlyList<string> Words, bool IncludeDefinitions = true)
    : IRequest<Result<WordPronunciationsBatchResponse>>
{
    public const int MaxBatchSize = 50;
}
