namespace SharpNote.Application.Pronunciations;

public sealed record WordDefinitionEntry(string? PartOfSpeech, string? Phonetic, IReadOnlyList<string> Definitions);

public sealed record WordPronunciationResponse(
    string Word,
    string? Phonetic,
    string AudioUrl,
    string Provider,
    IReadOnlyList<WordDefinitionEntry> Entries
);
