using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Media;

public sealed class MediaAsset : Entity
{
    public const int MaxFileNameLength = 255;

    public const int MaxContentTypeLength = 128;

    public const int MaxStorageKeyLength = 512;

    public const int Sha256Length = 64;

    private MediaAsset(
        Guid id,
        Guid ownerUserId,
        Guid? notebookId,
        MediaKind kind,
        string storageKey,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256,
        DateTimeOffset createdAtUtc
    )
        : base(id)
    {
        OwnerUserId = ownerUserId;
        NotebookId = notebookId;
        Kind = kind;
        StorageKey = storageKey;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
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

    public string StorageKey { get; private set; }

    public string FileName { get; private set; }

    public string ContentType { get; private set; }

    public long SizeBytes { get; private set; }

    public string Sha256 { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static MediaAsset Create(
        Guid ownerUserId,
        MediaKind kind,
        string storageKey,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256,
        DateTimeOffset createdAtUtc,
        Guid? notebookId = null,
        Guid? id = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfEqual(ownerUserId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);

        var assetId = id ?? Guid.CreateVersion7();
        ArgumentOutOfRangeException.ThrowIfEqual(assetId, Guid.Empty);

        return new MediaAsset(assetId, ownerUserId, notebookId, kind, storageKey, fileName, contentType, sizeBytes, sha256, createdAtUtc);
    }
}
