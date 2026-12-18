using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.DeleteMedia;
using SharpNote.Application.Media.GetMediaContent;
using SharpNote.Application.Media.GetMediaQuota;
using SharpNote.Application.Media.SignMediaUrls;
using SharpNote.Application.Media.UploadMedia;
using SharpNote.Application.Media.UserStorage;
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
public sealed class MediaController(ISender sender, IMediaUploadTicketService uploadTicketService) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = McpAuthenticationDefaults.MediaWritePolicy)]
    [EnableRateLimiting(RateLimiterExtensions.MediaUploadPolicy)]
    [Consumes("multipart/form-data")]
    [MediaUploadSizeLimit]
    [ProducesResponseType<MediaAssetResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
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
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status507InsufficientStorage)]
    public async Task<ActionResult<MediaAssetResponse>> TicketUpload(
        [FromQuery] string? ticket,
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

        if (payload.NotebookId is { } lockedNotebookId)
        {
            if (notebookId is { } formNotebookId && formNotebookId != lockedNotebookId)
            {
                return this.ToProblem(
                    Error.Validation("media.ticket_notebook_mismatch", "Upload ticket is bound to a different notebook.")
                );
            }

            notebookId = lockedNotebookId;
        }

        await using var stream = file.OpenReadStream();
        var result = await sender.Send(
            new UploadMediaCommand(file.FileName, file.ContentType, file.Length, stream, parsedKind, notebookId, payload.UserId),
            cancellationToken
        );

        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        uploadTicketService.MarkConsumed(payload.TicketId, payload.ExpiresAtUtc);
        return CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

    [HttpGet("quota")]
    [Authorize(Policy = McpAuthenticationDefaults.MediaReadPolicy)]
    [ProducesResponseType<MediaQuotaResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<MediaQuotaResponse>> Quota(CancellationToken cancellationToken = default) =>
        sender.Send(new GetMediaQuotaQuery(), cancellationToken).ToActionResult(this);

    [HttpPost("presign")]
    [EnableRateLimiting(RateLimiterExtensions.MediaUploadPolicy)]
    [ProducesResponseType<PresignUploadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public Task<ActionResult<PresignUploadResponse>> Presign(PresignUploadRequest request, CancellationToken cancellationToken = default)
    {
        if (!MediaFileRules.TryParseKind(request.Kind, out var parsedKind))
        {
            return Task.FromResult<ActionResult<PresignUploadResponse>>(
                this.ToProblem(MediaErrors.UnsupportedFileType("Media 'kind' must be image, audio, or subtitle."))
            );
        }

        return sender
            .Send(new PresignUserUploadCommand(request.FileName, request.ContentType, request.SizeBytes, parsedKind), cancellationToken)
            .ToActionResult(this);
    }

    [HttpPost("complete")]
    [ProducesResponseType<MediaAssetResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<MediaAssetResponse>> Complete(
        CompleteUploadRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!MediaFileRules.TryParseKind(request.Kind, out var parsedKind))
        {
            return this.ToProblem(MediaErrors.UnsupportedFileType("Media 'kind' must be image, audio, or subtitle."));
        }

        var result = await sender.Send(
            new CompleteUserUploadCommand(
                request.StorageKey,
                request.FileName,
                request.ContentType,
                request.SizeBytes,
                request.Sha256,
                parsedKind,
                request.NotebookId
            ),
            cancellationToken
        );

        return result.Error is { } error
            ? this.ToProblem(error)
            : CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

    [HttpPost("sign")]
    [AllowAnonymous]
    [ProducesResponseType<SignMediaUrlsResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<SignMediaUrlsResponse>> Sign(
        SignMediaUrlsRequest request,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) => sender.Send(new SignMediaUrlsCommand(request.Ids, code), cancellationToken).ToActionResult(this);

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status206PartialContent)]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(
        Guid id,
        [FromQuery] long? exp = null,
        [FromQuery] string? sig = null,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    )
    {
        var result = await sender.Send(new GetMediaContentQuery(id, exp, sig, code), cancellationToken);
        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        var media = result.Value!;
        if (!string.IsNullOrWhiteSpace(media.RedirectUrl))
        {
            return Redirect(media.RedirectUrl);
        }

        Response.Headers[HeaderNames.CacheControl] = "private, max-age=3600";
        var entityTag = new EntityTagHeaderValue($"\"{media.Sha256}\"");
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

public sealed record SignMediaUrlsRequest(IReadOnlyList<Guid> Ids);

public sealed record PresignUploadRequest(string FileName, string? ContentType, long SizeBytes, string? Kind = null);

public sealed record CompleteUploadRequest(
    string StorageKey,
    string FileName,
    string? ContentType,
    long SizeBytes,
    string? Sha256 = null,
    string? Kind = null,
    Guid? NotebookId = null
);
