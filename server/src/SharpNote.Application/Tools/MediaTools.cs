using System.ComponentModel;
using SharpNote.Application.Ai;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media;
using SharpNote.Application.Media.DeleteMedia;
using SharpNote.Application.Media.GetMediaQuota;
using SharpNote.Application.Media.UploadTicket;

namespace SharpNote.Application.Tools;

[SharpNoteToolType]
public sealed class MediaTools(ISender sender, IToolScopeAccessor scopeAccessor)
{
    [SharpNoteTool(Name = "create_media_upload_ticket", RequiredMode = AiPermissionMode.Write)]
    [Description(
        "Create a short-lived (15-minute), reusable stateless HTTP upload URL bound to a required notebookId for uploading any number of image, audio, or subtitle files via multipart/form-data (form field 'file') without needing an Authorization header. Rejects .md files (use import_page_markdown for Markdown). Neither success nor failure consumes the ticket or extends its expiry."
    )]
    public async Task<string> CreateMediaUploadTicket(
        [Description("Required notebook ID to bind uploaded media assets to.")] Guid notebookId,
        [Description("Optional media kind restriction: 'image', 'audio', or 'subtitle'.")] string? kind = null,
        CancellationToken cancellationToken = default
    )
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        if (!MediaFileRules.TryParseKind(kind, out var parsedKind))
        {
            throw new ToolExecutionException("media.unsupported_file_type: Media 'kind' must be image, audio, or subtitle.");
        }

        return ToolExecution.UnwrapToJson(await sender.Send(new CreateMediaUploadTicketCommand(notebookId, parsedKind), cancellationToken));
    }

    [SharpNoteTool(Name = "get_media_quota", ReadOnly = true, Idempotent = true)]
    [Description("Get the current user's media storage quota (usedBytes, maxTotalBytes, remainingBytes, maxFileSizeBytes).")]
    public async Task<string> GetMediaQuota(CancellationToken cancellationToken = default) =>
        ToolExecution.UnwrapToJson(await sender.Send(new GetMediaQuotaQuery(), cancellationToken));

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
