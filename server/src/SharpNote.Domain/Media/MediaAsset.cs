using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Media;

public sealed class MediaAsset : Entity
{
    public const int MaxFileNameLength = 255;

    public const int MaxContentTypeLength = 128;

    public const int MaxStorageKeyLength = 512;

    public const int MaxExternalUrlLength = 2048;

    public const int Sha256Length = 64;

    private MediaAsset(
        Guid id,
        Guid ownerUserId,
        Guid? notebookId,
        MediaKind kind,
        MediaStorageProvider storageProvider,
        string storageKey,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256,
        string? externalUrl,
        DateTimeOffset createdAtUtc
    )
        : base(id)
    {
        OwnerUserId = ownerUserId;
        NotebookId = notebookId;
        Kind = kind;
        StorageProvider = storageProvider;
        StorageKey = storageKey;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        ExternalUrl = externalUrl;
        CreatedAtUtc = createdAtUtc;
    }

    private MediaAsset()
        : base(Guid.Empty)
    {
        StorageKey = string.Empty;
        FileName = string.Empty;
        ContentType = string.Empty;
        Sha256 = string.Empty;
    }

    public Guid OwnerUserId { get; private set; }

    public Guid? NotebookId { get; private set; }

    public MediaKind Kind { get; private set; }

    public MediaStorageProvider StorageProvider { get; private set; }

    public string StorageKey { get; private set; }

    public string FileName { get; private set; }

    public string ContentType { get; private set; }

    public long SizeBytes { get; private set; }

    public string Sha256 { get; private set; }

    public string? ExternalUrl { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static MediaAsset CreateLocal(
        Guid ownerUserId,
        MediaKind kind,
        string storageKey,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256,
        DateTimeOffset createdAtUtc,
        Guid? notebookId = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfEqual(ownerUserId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);

        return new MediaAsset(
            Guid.NewGuid(),
            ownerUserId,
            notebookId,
            kind,
            MediaStorageProvider.Local,
            storageKey,
            fileName,
            contentType,
            sizeBytes,
            sha256,
            null,
            createdAtUtc
        );
    }

    public static MediaAsset CreateUserS3(
        Guid ownerUserId,
        MediaKind kind,
        string storageKey,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256,
        string? externalUrl,
        DateTimeOffset createdAtUtc,
        Guid? notebookId = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfEqual(ownerUserId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);

        return new MediaAsset(
            Guid.NewGuid(),
            ownerUserId,
            notebookId,
            kind,
            MediaStorageProvider.UserS3,
            storageKey,
            fileName,
            contentType,
            sizeBytes,
            sha256,
            externalUrl,
            createdAtUtc
        );
    }
}
