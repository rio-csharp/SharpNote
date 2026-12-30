using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.GetWordPronunciation;

public sealed record GetWordPronunciationQuery(string Word) : IQuery<Result<WordPronunciationResponse>>;
