using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.GetWordPronunciation;

public sealed record GetWordPronunciationQuery(string Word) : IRequest<Result<WordPronunciationResponse>>;

public sealed class GetWordPronunciationHandler(WordPronunciationResolver resolver)
    : IRequestHandler<GetWordPronunciationQuery, Result<WordPronunciationResponse>>
{
    public async Task<Result<WordPronunciationResponse>> Handle(GetWordPronunciationQuery request, CancellationToken cancellationToken)
    {
        var result = await resolver.ResolveAsync(request.Word, cancellationToken);
        if (result.Error is { } error)
        {
            return error;
        }

        var entry = result.Value!;
        var entries = MerriamWebsterPayloadParser.ExtractEntries(entry.RawPayloadJson);
        return Result.Success(
            new WordPronunciationResponse(
                entry.DisplayWord,
                entry.Phonetic,
                $"/api/pronunciations/{Uri.EscapeDataString(entry.NormalizedWord)}/audio",
                entry.Provider,
                entries
            )
        );
    }
}
