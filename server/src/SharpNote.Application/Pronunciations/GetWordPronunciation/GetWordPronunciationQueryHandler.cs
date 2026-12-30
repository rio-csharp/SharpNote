using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.GetWordPronunciation;

public sealed class GetWordPronunciationQueryHandler(WordPronunciationResolver resolver)
    : IQueryHandler<GetWordPronunciationQuery, Result<WordPronunciationResponse>>
{
    public async Task<Result<WordPronunciationResponse>> Handle(GetWordPronunciationQuery request, CancellationToken cancellationToken)
    {
        var result = await resolver.ResolveAsync(request.Word, cancellationToken);
        if (result.Error is { } error)
        {
            return error;
        }

        return Result.Success(PronunciationResponseMapper.ToResponse(result.Value!));
    }
}
