using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Media;

public sealed class UserStorageConfig : Entity
{
    public const int MaxEndpointLength = 512;

    public const int MaxRegionLength = 64;

    public const int MaxBucketLength = 128;

    public const int MaxAccessKeyLength = 256;

    public const int MaxEncryptedSecretLength = 1024;

    public const int MaxPublicBaseUrlLength = 512;

    private UserStorageConfig(
        Guid id,
        Guid userId,
        bool enabled,
        string endpoint,
        string region,
        string bucket,
        string accessKeyId,
        string encryptedSecretAccessKey,
        string? publicBaseUrl,
        bool forcePathStyle,
        DateTimeOffset updatedAtUtc
    )
        : base(id)
    {
        UserId = userId;
        Enabled = enabled;
        Endpoint = endpoint;
        Region = region;
        Bucket = bucket;
        AccessKeyId = accessKeyId;
        EncryptedSecretAccessKey = encryptedSecretAccessKey;
        PublicBaseUrl = publicBaseUrl;
        ForcePathStyle = forcePathStyle;
        UpdatedAtUtc = updatedAtUtc;
    }

    private UserStorageConfig()
        : base(Guid.Empty)
    {
        Endpoint = string.Empty;
        Region = string.Empty;
        Bucket = string.Empty;
        AccessKeyId = string.Empty;
        EncryptedSecretAccessKey = string.Empty;
    }

    public Guid UserId { get; private set; }

    public bool Enabled { get; private set; }

    public string Endpoint { get; private set; }

    public string Region { get; private set; }

    public string Bucket { get; private set; }

    public string AccessKeyId { get; private set; }

    public string EncryptedSecretAccessKey { get; private set; }

    public string? PublicBaseUrl { get; private set; }

    public bool ForcePathStyle { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static UserStorageConfig Create(
        Guid userId,
        bool enabled,
        string endpoint,
        string region,
        string bucket,
        string accessKeyId,
        string encryptedSecretAccessKey,
        string? publicBaseUrl,
        bool forcePathStyle,
        DateTimeOffset nowUtc
    )
    {
        ArgumentOutOfRangeException.ThrowIfEqual(userId, Guid.Empty);
        return new UserStorageConfig(
            Guid.NewGuid(),
            userId,
            enabled,
            endpoint,
            region,
            bucket,
            accessKeyId,
            encryptedSecretAccessKey,
            publicBaseUrl,
            forcePathStyle,
            nowUtc
        );
    }

    public void Update(
        bool enabled,
        string endpoint,
        string region,
        string bucket,
        string accessKeyId,
        string? encryptedSecretAccessKey,
        string? publicBaseUrl,
        bool forcePathStyle,
        DateTimeOffset nowUtc
    )
    {
        Enabled = enabled;
        Endpoint = endpoint;
        Region = region;
        Bucket = bucket;
        AccessKeyId = accessKeyId;
        if (!string.IsNullOrEmpty(encryptedSecretAccessKey))
        {
            EncryptedSecretAccessKey = encryptedSecretAccessKey;
        }
        PublicBaseUrl = publicBaseUrl;
        ForcePathStyle = forcePathStyle;
        UpdatedAtUtc = nowUtc;
    }
}
