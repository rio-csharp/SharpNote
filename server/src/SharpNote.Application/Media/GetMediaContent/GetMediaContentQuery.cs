using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Media.GetMediaContent;

public sealed record MediaContentResult(
    Stream? Content,
    string ContentType,
    string FileName,
    string Sha256,
    long SizeBytes,
    bool NotModified = false,
    string? StorageKey = null
);

public sealed record GetMediaContentQuery(Guid Id, string? AccessCode = null, string? IfNoneMatch = null, bool MetadataOnly = false)
    : IRequest<Result<MediaContentResult>>;
