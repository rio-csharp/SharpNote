using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.UploadMedia;

public sealed record UploadMediaCommand(
    string FileName,
    string? ContentType,
    long Length,
    Stream Content,
    MediaKind? Kind = null,
    Guid? NotebookId = null,
    Guid? OwnerUserId = null
) : ICommand<Result<MediaAssetResponse>>;
