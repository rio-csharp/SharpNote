using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.GetWordPronunciationAudio;

public sealed record WordPronunciationAudioResult(Stream Content, string ContentType, string Sha256);

public sealed record GetWordPronunciationAudioQuery(string Word) : IRequest<Result<WordPronunciationAudioResult>>;
