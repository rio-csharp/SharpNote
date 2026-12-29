using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.AuthorizeWordPronunciationAudio;

public sealed class AuthorizeWordPronunciationAudioQueryHandler(WordPronunciationResolver resolver)
    : IQueryHandler<AuthorizeWordPronunciationAudioQuery, Result<WordPronunciationAudioAuthorizationResult>>
{
    public async Task<Result<WordPronunciationAudioAuthorizationResult>> Handle(
        AuthorizeWordPronunciationAudioQuery request,
        CancellationToken cancellationToken
    )
    {
        var result = await resolver.ResolveAsync(request.Word, cancellationToken);
        if (result.Error is { } error)
        {
            return error;
        }

        var entry = result.Value!;
        if (string.IsNullOrWhiteSpace(entry.AudioStorageKey) || string.IsNullOrWhiteSpace(entry.Sha256))
        {
            return PronunciationErrors.NotFound(entry.NormalizedWord);
        }

        return Result.Success(
            new WordPronunciationAudioAuthorizationResult(
                entry.AudioStorageKey,
                entry.ContentType ?? "audio/mpeg",
                entry.Sha256,
                entry.SizeBytes ?? 0
            )
        );
    }
}
