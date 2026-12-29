using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pronunciations.GetWordPronunciation;

public sealed record GetWordPronunciationQuery(string Word) : IRequest<Result<WordPronunciationResponse>>;
