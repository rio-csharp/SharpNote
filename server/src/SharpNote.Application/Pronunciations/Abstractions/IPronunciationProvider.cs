namespace SharpNote.Application.Pronunciations.Abstractions;

public sealed record PronunciationLookupResult(
    bool Found,
    bool UpstreamFailed,
    string? DisplayWord,
    string? Phonetic,
    byte[]? AudioBytes,
    string? ContentType,
    string? RawPayloadJson = null
)
{
    public static PronunciationLookupResult NotFoundResult(string? rawPayloadJson = null) =>
        new(false, false, null, null, null, null, rawPayloadJson);

    public static PronunciationLookupResult FailedResult() => new(false, true, null, null, null, null);

    public static PronunciationLookupResult FoundResult(
        string displayWord,
        string? phonetic,
        byte[] audioBytes,
        string contentType,
        string? rawPayloadJson = null
    ) => new(true, false, displayWord, phonetic, audioBytes, contentType, rawPayloadJson);
}

public interface IPronunciationProvider
{
    string Name { get; }

    Task<PronunciationLookupResult> LookupAsync(string normalizedWord, CancellationToken cancellationToken);
}
