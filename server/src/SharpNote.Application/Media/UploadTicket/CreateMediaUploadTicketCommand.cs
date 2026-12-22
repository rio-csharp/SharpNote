using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.UploadTicket;

public sealed record MediaUploadTicketResponse(
    string UploadUrl,
    string RelativeUploadUrl,
    string Method,
    string ContentType,
    string FormField,
    string TicketHeader,
    string Ticket,
    DateTimeOffset ExpiresAtUtc,
    long MaxFileSizeBytes,
    string? Kind,
    Guid NotebookId,
    IReadOnlyList<string> AllowedExtensions,
    string CurlExample
);

public sealed record CreateMediaUploadTicketCommand(Guid NotebookId, MediaKind? Kind = null) : IRequest<Result<MediaUploadTicketResponse>>;
