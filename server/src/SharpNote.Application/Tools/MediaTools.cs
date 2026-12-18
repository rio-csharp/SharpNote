using System.ComponentModel;
using SharpNote.Application.Ai;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media;
using SharpNote.Application.Media.DeleteMedia;
using SharpNote.Application.Media.GetMediaQuota;
using SharpNote.Application.Media.SignMediaUrls;
using SharpNote.Application.Media.UploadTicket;

namespace SharpNote.Application.Tools;

[SharpNoteToolType]
public sealed class MediaTools(ISender sender, IToolScopeAccessor scopeAccessor)
{
    [SharpNoteTool(Name = "create_media_upload_ticket", RequiredMode = AiPermissionMode.Write)]
    [Description(
        "Create a short-lived, single-use HTTP upload URL for uploading an image, audio, or subtitle file via multipart/form-data (form field 'file') without needing an Authorization header. Pass notebookId when embedding the uploaded media into a shared or public notebook so readers can access it."
    )]
    public async Task<string> CreateMediaUploadTicket(
        [Description("Optional media kind restriction: 'image', 'audio', or 'subtitle'.")] string? kind = null,
        [Description("Optional notebook ID to associate with the uploaded media for shared/public read access.")] Guid? notebookId = null,
        CancellationToken cancellationToken = default
    )
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        if (!MediaFileRules.TryParseKind(kind, out var parsedKind))
        {
            throw new ToolExecutionException("media.unsupported_file_type: Media 'kind' must be image, audio, or subtitle.");
        }

        return ToolExecution.UnwrapToJson(await sender.Send(new CreateMediaUploadTicketCommand(parsedKind, notebookId), cancellationToken));
    }

    [SharpNoteTool(Name = "get_media_quota", ReadOnly = true, Idempotent = true)]
    [Description("Get the server media storage quota (usedBytes, maxTotalBytes, remainingBytes, maxFileSizeBytes).")]
    public async Task<string> GetMediaQuota(CancellationToken cancellationToken = default) =>
        ToolExecution.UnwrapToJson(await sender.Send(new GetMediaQuotaQuery(), cancellationToken));

    [SharpNoteTool(Name = "sign_media_urls", ReadOnly = true, Idempotent = true)]
    [Description("Generate temporary signed download URLs for one or more accessible media asset IDs.")]
    public async Task<string> SignMediaUrls(
        [Description("List of media asset IDs to sign (up to 100).")] IReadOnlyList<Guid> mediaIds,
        [Description("Optional access code for a private notebook.")] string? accessCode = null,
        CancellationToken cancellationToken = default
    ) => ToolExecution.UnwrapToJson(await sender.Send(new SignMediaUrlsCommand(mediaIds, accessCode), cancellationToken));

    [SharpNoteTool(Name = "delete_media", Destructive = true, RequiredMode = AiPermissionMode.Write)]
    [Description("Permanently delete a media asset owned by the current user.")]
    public async Task<string> DeleteMedia(
        [Description("Media asset ID to delete.")] Guid mediaId,
        CancellationToken cancellationToken = default
    )
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapUnit(await sender.Send(new DeleteMediaCommand(mediaId), cancellationToken), "Media deleted.");
    }
}
