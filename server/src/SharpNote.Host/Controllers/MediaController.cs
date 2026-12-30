using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.DeleteMedia;
using SharpNote.Application.Media.GetMediaContent;
using SharpNote.Application.Media.GetMediaQuota;
using SharpNote.Application.Media.UploadMedia;
using SharpNote.Domain.Media;
using SharpNote.Host.Authentication;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/media")]
[Tags("Media")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class MediaController(
    ISender sender,
    IMediaUploadTicketService uploadTicketService,
    IOptions<MediaWorkerOptions> mediaWorkerOptions
) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = McpAuthenticationDefaults.MediaWritePolicy)]
    [EnableRateLimiting(RateLimiterExtensions.MediaUploadPolicy)]
    [Consumes("multipart/form-data")]
    [MediaUploadSizeLimit]
    [ProducesResponseType<MediaAssetResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status507InsufficientStorage)]
    public Task<ActionResult<MediaAssetResponse>> Upload(
        IFormFile? file,
        [FromForm] string? kind = null,
        [FromForm] Guid? notebookId = null,
        CancellationToken cancellationToken = default
    ) => ExecuteUploadAsync(file, kind, notebookId, ownerUserId: null, lockedKind: null, lockedNotebookId: null, cancellationToken);

    [HttpPost("ticket-upload")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterExtensions.MediaUploadPolicy)]
    [Consumes("multipart/form-data")]
    [MediaUploadSizeLimit]
    [ProducesResponseType<MediaAssetResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status507InsufficientStorage)]
    public Task<ActionResult<MediaAssetResponse>> TicketUpload(
        [FromHeader(Name = SharpNoteHeaders.UploadTicket)] string? ticket,
        IFormFile? file,
        [FromForm] string? kind = null,
        [FromForm] Guid? notebookId = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!uploadTicketService.TryValidate(ticket, out var payload) || payload is null)
        {
            return Task.FromResult<ActionResult<MediaAssetResponse>>(this.ToProblem(MediaErrors.InvalidUploadTicket()));
        }

        return ExecuteUploadAsync(file, kind, notebookId, payload.UserId, payload.Kind, payload.NotebookId, cancellationToken);
    }

    [HttpGet("quota")]
    [Authorize(Policy = McpAuthenticationDefaults.MediaReadPolicy)]
    [ProducesResponseType<MediaQuotaResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<MediaQuotaResponse>> Quota(CancellationToken cancellationToken = default) =>
        sender.Send(new GetMediaQuotaQuery(), cancellationToken).ToActionResult(this);

    [HttpGet("{id:guid}/authorize")]
    [AllowAnonymous]
    [ProducesResponseType<MediaAuthorizeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> AuthorizeRead(
        Guid id,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!MediaWorkerAuth.IsAuthorized(Request, mediaWorkerOptions))
        {
            return Task.FromResult<IActionResult>(NotFound());
        }

        return HandleMediaReadAsync(
            id,
            code,
            metadataOnly: true,
            cacheControl: "private, no-store",
            (media, _) => Ok(new MediaAuthorizeResponse(media.StorageKey!, media.ContentType, media.Sha256, media.SizeBytes)),
            cancellationToken
        );
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status206PartialContent)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> Get(
        Guid id,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) =>
        HandleMediaReadAsync(
            id,
            code,
            metadataOnly: false,
            cacheControl: "private, no-cache",
            (media, entityTag) =>
                File(media.Content!, media.ContentType, enableRangeProcessing: true, lastModified: null, entityTag: entityTag),
            cancellationToken
        );

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = McpAuthenticationDefaults.MediaWritePolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default) =>
        sender.Send(new DeleteMediaCommand(id), cancellationToken).ToActionResult(this);

    private async Task<ActionResult<MediaAssetResponse>> ExecuteUploadAsync(
        IFormFile? file,
        string? kind,
        Guid? notebookId,
        Guid? ownerUserId,
        MediaKind? lockedKind,
        Guid? lockedNotebookId,
        CancellationToken cancellationToken
    )
    {
        if (file is null || file.Length <= 0)
        {
            return this.ToProblem(MediaErrors.EmptyFile());
        }

        if (!MediaFileRules.TryParseKind(kind, out var parsedKind))
        {
            return this.ToProblem(MediaErrors.UnsupportedFileType("Media 'kind' must be image, audio, or subtitle."));
        }

        if (lockedKind is { } requiredKind)
        {
            if (parsedKind is { } formKind && formKind != requiredKind)
            {
                return this.ToProblem(
                    MediaErrors.UnsupportedFileType($"Upload ticket is restricted to '{MediaFileRules.FormatKind(requiredKind)}' media.")
                );
            }

            parsedKind = requiredKind;
        }

        var targetNotebookId = notebookId;
        if (lockedNotebookId is { } requiredNotebookId)
        {
            if (notebookId is { } formNotebookId && formNotebookId != requiredNotebookId)
            {
                return this.ToProblem(
                    Error.Validation("media.ticket_notebook_mismatch", "Upload ticket is bound to a different notebook.")
                );
            }

            targetNotebookId = requiredNotebookId;
        }

        await using var stream = file.OpenReadStream();
        var result = await sender.Send(
            new UploadMediaCommand(file.FileName, file.ContentType, file.Length, stream, parsedKind, targetNotebookId, ownerUserId),
            cancellationToken
        );

        return result.Error is { } error
            ? this.ToProblem(error)
            : CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

    private async Task<IActionResult> HandleMediaReadAsync(
        Guid id,
        string? code,
        bool metadataOnly,
        string cacheControl,
        Func<MediaContentResult, EntityTagHeaderValue, IActionResult> onModified,
        CancellationToken cancellationToken
    )
    {
        var ifNoneMatch = Request.Headers[HeaderNames.IfNoneMatch].ToString();
        var result = await sender.Send(
            new GetMediaContentQuery(id, code, string.IsNullOrWhiteSpace(ifNoneMatch) ? null : ifNoneMatch, MetadataOnly: metadataOnly),
            cancellationToken
        );
        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        var media = result.Value!;
        Response.Headers[HeaderNames.CacheControl] = cacheControl;
        var entityTag = new EntityTagHeaderValue($"\"{media.Sha256}\"");
        if (media.NotModified)
        {
            Response.Headers[HeaderNames.ETag] = entityTag.ToString();
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return onModified(media, entityTag);
    }
}
