using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Application.Pronunciations.GetWordPronunciationAudio;

public sealed record WordPronunciationAudioResult(Stream Content, string ContentType, string Sha256);

public sealed record GetWordPronunciationAudioQuery(string Word) : IRequest<Result<WordPronunciationAudioResult>>;

public sealed class GetWordPronunciationAudioHandler(WordPronunciationResolver resolver, IMediaStorage mediaStorage)
    : IRequestHandler<GetWordPronunciationAudioQuery, Result<WordPronunciationAudioResult>>
{
    public async Task<Result<WordPronunciationAudioResult>> Handle(
        GetWordPronunciationAudioQuery request,
        CancellationToken cancellationToken
    )
    {
        var result = await resolver.ResolveAsync(request.Word, cancellationToken);
        if (result.Error is { } error)
        {
            return error;
        }

        var entry = result.Value!;
        var stream = await mediaStorage.OpenReadAsync(entry.AudioStorageKey!, cancellationToken);
        if (stream is null)
        {
            var refetched = await resolver.RefetchAsync(entry.NormalizedWord, cancellationToken);
            if (refetched.Error is { } refetchError)
            {
                return refetchError;
            }

            entry = refetched.Value!;
            stream = await mediaStorage.OpenReadAsync(entry.AudioStorageKey!, cancellationToken);
            if (stream is null)
            {
                return PronunciationErrors.NotFound(entry.NormalizedWord);
            }
        }

        return Result.Success(new WordPronunciationAudioResult(stream, entry.ContentType ?? "audio/mpeg", entry.Sha256!));
    }
}
