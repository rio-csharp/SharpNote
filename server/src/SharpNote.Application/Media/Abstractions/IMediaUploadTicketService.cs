using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.Abstractions;

public sealed record MediaUploadTicketPayload(Guid TicketId, Guid UserId, MediaKind? Kind, Guid? NotebookId, DateTimeOffset ExpiresAtUtc);

public sealed record IssuedMediaUploadTicket(string Ticket, DateTimeOffset ExpiresAtUtc);

public interface IMediaUploadTicketService
{
    IssuedMediaUploadTicket CreateTicket(Guid userId, MediaKind? kind, Guid? notebookId, TimeSpan lifetime);

    bool TryValidate(string? ticket, out MediaUploadTicketPayload? payload);

    void MarkConsumed(Guid ticketId, DateTimeOffset expiresAtUtc);
}
