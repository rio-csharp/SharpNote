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
    public async Task<ActionResult<MediaAssetResponse>> Upload(
        IFormFile? file,
        [FromForm] string? kind = null,
        [FromForm] Guid? notebookId = null,
        CancellationToken cancellationToken = default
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

        await using var stream = file.OpenReadStream();
        var result = await sender.Send(
            new UploadMediaCommand(file.FileName, file.ContentType, file.Length, stream, parsedKind, notebookId),
            cancellationToken
        );

        return result.Error is { } error
            ? this.ToProblem(error)
            : CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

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
    public async Task<ActionResult<MediaAssetResponse>> TicketUpload(
        [FromHeader(Name = SharpNoteHeaders.UploadTicket)] string? ticket,
        IFormFile? file,
        [FromForm] string? kind = null,
        [FromForm] Guid? notebookId = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!uploadTicketService.TryValidate(ticket, out var payload) || payload is null)
        {
            return this.ToProblem(MediaErrors.InvalidUploadTicket());
        }

        if (file is null || file.Length <= 0)
        {
            return this.ToProblem(MediaErrors.EmptyFile());
        }

        if (!MediaFileRules.TryParseKind(kind, out var parsedKind))
        {
            return this.ToProblem(MediaErrors.UnsupportedFileType("Media 'kind' must be image, audio, or subtitle."));
        }

        if (payload.Kind is { } lockedKind)
        {
            if (parsedKind is { } formKind && formKind != lockedKind)
            {
                return this.ToProblem(
                    MediaErrors.UnsupportedFileType($"Upload ticket is restricted to '{MediaFileRules.FormatKind(lockedKind)}' media.")
                );
            }

            parsedKind = lockedKind;
        }

        if (notebookId is { } formNotebookId && formNotebookId != payload.NotebookId)
        {
            return this.ToProblem(Error.Validation("media.ticket_notebook_mismatch", "Upload ticket is bound to a different notebook."));
        }

        await using var stream = file.OpenReadStream();
        var result = await sender.Send(
            new UploadMediaCommand(file.FileName, file.ContentType, file.Length, stream, parsedKind, payload.NotebookId, payload.UserId),
            cancellationToken
        );

        return result.Error is { } error
            ? this.ToProblem(error)
            : CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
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
    public async Task<IActionResult> AuthorizeRead(
        Guid id,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!MediaWorkerAuth.IsAuthorized(Request, mediaWorkerOptions))
        {
            return NotFound();
        }

        var ifNoneMatch = Request.Headers[HeaderNames.IfNoneMatch].ToString();
        var result = await sender.Send(
            new GetMediaContentQuery(id, code, string.IsNullOrWhiteSpace(ifNoneMatch) ? null : ifNoneMatch, MetadataOnly: true),
            cancellationToken
        );
        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        var media = result.Value!;
        Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        var entityTag = new EntityTagHeaderValue($"\"{media.Sha256}\"");
        if (media.NotModified)
        {
            Response.Headers[HeaderNames.ETag] = entityTag.ToString();
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return Ok(new MediaAuthorizeResponse(media.StorageKey!, media.ContentType, media.Sha256, media.SizeBytes));
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status206PartialContent)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Get(
        Guid id,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    )
    {
        var ifNoneMatch = Request.Headers[HeaderNames.IfNoneMatch].ToString();
        var result = await sender.Send(
            new GetMediaContentQuery(id, code, string.IsNullOrWhiteSpace(ifNoneMatch) ? null : ifNoneMatch),
            cancellationToken
        );
        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        var media = result.Value!;
        Response.Headers[HeaderNames.CacheControl] = "private, no-cache";
        var entityTag = new EntityTagHeaderValue($"\"{media.Sha256}\"");
        if (media.NotModified)
        {
            Response.Headers[HeaderNames.ETag] = entityTag.ToString();
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return File(media.Content!, media.ContentType, enableRangeProcessing: true, lastModified: null, entityTag: entityTag);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = McpAuthenticationDefaults.MediaWritePolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default) =>
        sender.Send(new DeleteMediaCommand(id), cancellationToken).ToActionResult(this);
}

public sealed record MediaAuthorizeResponse(string StorageKey, string ContentType, string Sha256, long SizeBytes);
