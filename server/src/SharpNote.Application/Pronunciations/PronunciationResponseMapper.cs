using SharpNote.Domain.Pronunciations;

namespace SharpNote.Application.Pronunciations;

internal static class PronunciationResponseMapper
{
    public static WordPronunciationResponse ToResponse(WordPronunciation entry, bool includeDefinitions = true)
    {
        IReadOnlyList<WordDefinitionEntry> entries = includeDefinitions
            ? MerriamWebsterPayloadParser.ExtractEntries(entry.RawPayloadJson)
            : [];

        return new WordPronunciationResponse(
            entry.DisplayWord,
            entry.Phonetic,
            $"/api/pronunciations/{Uri.EscapeDataString(entry.NormalizedWord)}/audio",
            entry.Provider,
            entries
        );
    }
}
