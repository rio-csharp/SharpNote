namespace SharpNote.Application.Media;

public sealed record MediaAssetResponse(
    Guid Id,
    string Kind,
    string Url,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset CreatedAtUtc
);

public sealed record MediaQuotaResponse(long UsedBytes, long MaxTotalBytes, long RemainingBytes, long MaxFileSizeBytes);
