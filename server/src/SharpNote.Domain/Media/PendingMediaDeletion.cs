using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Media;

public sealed class PendingMediaDeletion : Entity
{
    public const int MaxStorageKeyLength = 512;

    private PendingMediaDeletion()
        : base(Guid.Empty) { }

    private PendingMediaDeletion(Guid id, string storageKey, DateTimeOffset createdAtUtc)
        : base(id)
    {
        StorageKey = storageKey;
        CreatedAtUtc = createdAtUtc;
        Attempts = 0;
        NextAttemptAtUtc = createdAtUtc;
    }

    public string StorageKey { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAtUtc { get; private set; }

    public static PendingMediaDeletion Create(string storageKey, DateTimeOffset createdAtUtc)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || storageKey.Length > MaxStorageKeyLength)
        {
            throw new ArgumentException("A valid storage key is required.", nameof(storageKey));
        }

        return new PendingMediaDeletion(Guid.CreateVersion7(), storageKey.Trim(), createdAtUtc);
    }

    public void RecordFailure(DateTimeOffset nowUtc)
    {
        Attempts++;
        var delaySeconds = Math.Min(3600, 30 * (1 << Math.Min(Attempts - 1, 7)));
        NextAttemptAtUtc = nowUtc.AddSeconds(delaySeconds);
    }
}
