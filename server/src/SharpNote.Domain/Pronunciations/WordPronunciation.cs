using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Pronunciations;

public sealed class WordPronunciation : Entity
{
    public const int MaxWordLength = 128;

    public const int MaxPhoneticLength = 128;

    public const int MaxStorageKeyLength = 512;

    public const int MaxContentTypeLength = 64;

    public const int MaxProviderLength = 64;

    public const int Sha256Length = 64;

    private WordPronunciation(
        Guid id,
        string normalizedWord,
        string displayWord,
        WordPronunciationStatus status,
        string? phonetic,
        string? audioStorageKey,
        string? contentType,
        long? sizeBytes,
        string? sha256,
        string? rawPayloadJson,
        string provider,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc
    )
        : base(id)
    {
        NormalizedWord = normalizedWord;
        DisplayWord = displayWord;
        Status = status;
        Phonetic = phonetic;
        AudioStorageKey = audioStorageKey;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        RawPayloadJson = rawPayloadJson;
        Provider = provider;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    private WordPronunciation()
        : base(Guid.Empty)
    {
        NormalizedWord = string.Empty;
        DisplayWord = string.Empty;
        Provider = string.Empty;
    }

    public string NormalizedWord { get; private set; }

    public string DisplayWord { get; private set; }

    public WordPronunciationStatus Status { get; private set; }

    public string? Phonetic { get; private set; }

    public string? AudioStorageKey { get; private set; }

    public string? ContentType { get; private set; }

    public long? SizeBytes { get; private set; }

    public string? Sha256 { get; private set; }

    public string? RawPayloadJson { get; private set; }

    public string Provider { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static WordPronunciation CreateAvailable(
        string normalizedWord,
        string displayWord,
        string? phonetic,
        string audioStorageKey,
        string contentType,
        long sizeBytes,
        string sha256,
        string provider,
        DateTimeOffset nowUtc,
        string? rawPayloadJson = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedWord);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayWord);
        ArgumentException.ThrowIfNullOrWhiteSpace(audioStorageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        return new WordPronunciation(
            Guid.NewGuid(),
            normalizedWord,
            displayWord,
            WordPronunciationStatus.Available,
            phonetic,
            audioStorageKey,
            contentType,
            sizeBytes,
            sha256,
            rawPayloadJson,
            provider,
            nowUtc,
            nowUtc
        );
    }

    public static WordPronunciation CreateNotFound(
        string normalizedWord,
        string provider,
        DateTimeOffset nowUtc,
        string? rawPayloadJson = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedWord);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        return new WordPronunciation(
            Guid.NewGuid(),
            normalizedWord,
            normalizedWord,
            WordPronunciationStatus.NotFound,
            null,
            null,
            null,
            null,
            null,
            rawPayloadJson,
            provider,
            nowUtc,
            nowUtc
        );
    }

    public void MarkAvailable(
        string displayWord,
        string? phonetic,
        string audioStorageKey,
        string contentType,
        long sizeBytes,
        string sha256,
        string provider,
        DateTimeOffset nowUtc,
        string? rawPayloadJson = null
    )
    {
        DisplayWord = displayWord;
        Status = WordPronunciationStatus.Available;
        Phonetic = phonetic;
        AudioStorageKey = audioStorageKey;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        RawPayloadJson = rawPayloadJson;
        Provider = provider;
        UpdatedAtUtc = nowUtc;
    }

    public void TouchNotFound(string provider, DateTimeOffset nowUtc, string? rawPayloadJson = null)
    {
        Status = WordPronunciationStatus.NotFound;
        RawPayloadJson = rawPayloadJson;
        Provider = provider;
        UpdatedAtUtc = nowUtc;
    }
}
