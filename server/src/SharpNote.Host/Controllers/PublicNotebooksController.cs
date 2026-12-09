using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.GetNotebookByUrl;
using SharpNote.Application.Notebooks.GetPublicNotebook;
using SharpNote.Application.Notebooks.ListPublicNotebooks;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/notebooks")]
[Tags("Notebooks")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class PublicNotebooksController(ISender sender) : ControllerBase
{
    [HttpGet("public")]
    [AllowAnonymous]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListPublic(
        [FromQuery] string? search = null,
        [FromQuery] string? sort = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = NotebookPaging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ListPublicNotebooksQuery(page, pageSize, search, sort), cancellationToken).ToActionResult(this);

    [HttpGet("public/{userName}/{slug}")]
    [AllowAnonymous]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<NotebookResponse>> GetPublic(string userName, string slug, CancellationToken cancellationToken) =>
        sender.Send(new GetPublicNotebookQuery(userName, slug), cancellationToken).ToActionResult(this);

    [HttpGet("by-url/{userName}/{slug}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType<NotebookReadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<NotebookReadResponse>> GetByUrl(
        string userName,
        string slug,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) =>
        sender
            .Send(new GetNotebookByUrlQuery(userName, slug, string.IsNullOrWhiteSpace(code) ? null : code), cancellationToken)
            .ToActionResult(this);
}
