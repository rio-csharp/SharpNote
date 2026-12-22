using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.UploadTicket;

public sealed record MediaUploadTicketResponse(
    string UploadUrl,
    string RelativeUploadUrl,
    string Method,
    string ContentType,
    string FormField,
    DateTimeOffset ExpiresAtUtc,
    long MaxFileSizeBytes,
    string? Kind,
    Guid? NotebookId,
    IReadOnlyList<string> AllowedExtensions,
    string CurlExample
);

public sealed record CreateMediaUploadTicketCommand(MediaKind? Kind = null, Guid? NotebookId = null)
    : IRequest<Result<MediaUploadTicketResponse>>;

public sealed class CreateMediaUploadTicketHandler(
    ICurrentUserService currentUserService,
    INotebookReadStore notebooks,
    IMediaUploadTicketService ticketService,
    IOAuthSettings oauthSettings,
    MediaOptions mediaOptions
) : IRequestHandler<CreateMediaUploadTicketCommand, Result<MediaUploadTicketResponse>>
{
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(10);

    public async Task<Result<MediaUploadTicketResponse>> Handle(CreateMediaUploadTicketCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        if (request.NotebookId is { } notebookId)
        {
            var notebook = await notebooks.FindByIdAsync(notebookId, cancellationToken);
            if (notebook is null || notebook.OwnerId != userResult.Value!.Id)
            {
                return NotebookErrors.NotFound;
            }

            if (notebook.IsTrashed)
            {
                return NotebookErrors.InTrash;
            }
        }

        var issued = ticketService.CreateTicket(userResult.Value!.Id, request.Kind, request.NotebookId, TicketLifetime);
        var relativeUploadUrl = $"/api/media/ticket-upload?ticket={Uri.EscapeDataString(issued.Ticket)}";
        var uploadUrl = $"{oauthSettings.PublicBaseUrl.TrimEnd('/')}{relativeUploadUrl}";
        var kindText = request.Kind is { } k ? MediaFileRules.FormatKind(k) : null;
        var sampleFile = request.Kind switch
        {
            MediaKind.Image => "/path/to/image.png",
            MediaKind.Audio => "/path/to/audio.mp3",
            MediaKind.Subtitle => "/path/to/subtitles.vtt",
            _ => "/path/to/file.mp3",
        };
        var curlExample = $"curl -X POST \"{uploadUrl}\" -F \"file=@{sampleFile}\"";

        return Result.Success(
            new MediaUploadTicketResponse(
                uploadUrl,
                relativeUploadUrl,
                "POST",
                "multipart/form-data",
                "file",
                issued.ExpiresAtUtc,
                mediaOptions.MaxFileSizeBytes,
                kindText,
                request.NotebookId,
                MediaFileRules.GetAllowedExtensions(request.Kind),
                curlExample
            )
        );
    }
}
