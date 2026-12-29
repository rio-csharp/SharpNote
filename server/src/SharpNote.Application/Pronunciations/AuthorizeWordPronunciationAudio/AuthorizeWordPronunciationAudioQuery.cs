using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.AuthorizeWordPronunciationAudio;

public sealed record WordPronunciationAudioAuthorizationResult(string StorageKey, string ContentType, string Sha256, long SizeBytes);

public sealed record AuthorizeWordPronunciationAudioQuery(string Word) : IQuery<Result<WordPronunciationAudioAuthorizationResult>>;
