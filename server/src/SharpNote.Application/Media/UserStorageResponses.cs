namespace SharpNote.Application.Media;

public sealed record UserStorageConfigResponse(
    bool Enabled,
    string Endpoint,
    string Region,
    string Bucket,
    string AccessKeyId,
    bool HasSecretAccessKey,
    string? PublicBaseUrl,
    bool ForcePathStyle,
    DateTimeOffset? UpdatedAtUtc
);

public sealed record PresignUploadResponse(string UploadUrl, string StorageKey, string ContentType, string? PublicUrl);
