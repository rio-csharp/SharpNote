using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.UploadTicket;

public sealed class CreateMediaUploadTicketCommandHandler(
    ICurrentUserService currentUserService,
    INotebookReadStore notebooks,
    IMediaUploadTicketService ticketService,
    IOAuthSettings oauthSettings,
    MediaOptions mediaOptions
) : IRequestHandler<CreateMediaUploadTicketCommand, Result<MediaUploadTicketResponse>>
{
    public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(15);

    public async Task<Result<MediaUploadTicketResponse>> Handle(CreateMediaUploadTicketCommand request, CancellationToken cancellationToken)
    {
        if (request.NotebookId == Guid.Empty)
        {
            return Error.Validation("media.notebook_required", "A target notebookId is required to issue an upload ticket.");
        }

        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var owner = userResult.Value!;
        var notebook = await notebooks.FindByIdAsync(request.NotebookId, cancellationToken);
        if (notebook is null || notebook.OwnerId != owner.Id)
        {
            return NotebookErrors.NotFound;
        }

        if (notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
        }

        const string ticketHeader = "X-Upload-Ticket";
        var issued = ticketService.CreateTicket(owner.Id, request.Kind, request.NotebookId, TicketLifetime);
        const string relativeUploadUrl = "/api/media/ticket-upload";
        var uploadUrl = $"{oauthSettings.PublicBaseUrl.TrimEnd('/')}{relativeUploadUrl}";
        var maxFileSizeBytes = Math.Min(owner.MaxFileSizeBytes, mediaOptions.MaxFileSizeBytes);
        var kindText = request.Kind is { } k ? MediaFileRules.FormatKind(k) : null;
        var sampleFile = request.Kind switch
        {
            MediaKind.Image => "/path/to/image.png",
            MediaKind.Audio => "/path/to/audio.mp3",
            MediaKind.Subtitle => "/path/to/subtitles.vtt",
            _ => "/path/to/file.mp3",
        };
        var curlExample = $"curl -X POST \"{uploadUrl}\" -H \"{ticketHeader}: {issued.Ticket}\" -F \"file=@{sampleFile}\"";

        return Result.Success(
            new MediaUploadTicketResponse(
                uploadUrl,
                relativeUploadUrl,
                "POST",
                "multipart/form-data",
                "file",
                ticketHeader,
                issued.Ticket,
                issued.ExpiresAtUtc,
                maxFileSizeBytes,
                kindText,
                request.NotebookId,
                MediaFileRules.GetAllowedExtensions(request.Kind),
                curlExample
            )
        );
    }
}
