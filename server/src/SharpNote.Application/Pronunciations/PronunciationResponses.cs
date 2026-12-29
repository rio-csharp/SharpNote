namespace SharpNote.Application.Pronunciations;

public sealed record WordDefinitionEntry(string? PartOfSpeech, string? Phonetic, IReadOnlyList<string> Definitions);

public sealed record WordPronunciationResponse(
    string Word,
    string? Phonetic,
    string AudioUrl,
    string Provider,
    IReadOnlyList<WordDefinitionEntry> Entries
);

public sealed record WordPronunciationBatchItem(string Query, WordPronunciationResponse? Result, string? ErrorCode, string? ErrorMessage);

public sealed record WordPronunciationsBatchResponse(IReadOnlyList<WordPronunciationBatchItem> Items);
