using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Application.Common;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.ChangePageSlug;
using SharpNote.Application.Pages.CreatePage;
using SharpNote.Application.Pages.DeletePage;
using SharpNote.Application.Pages.GetNotebookPageTree;
using SharpNote.Application.Pages.GetPage;
using SharpNote.Application.Pages.GetPageByUrl;
using SharpNote.Application.Pages.ListTrashedPages;
using SharpNote.Application.Pages.MovePage;
using SharpNote.Application.Pages.RestorePage;
using SharpNote.Application.Pages.TrashPage;
using SharpNote.Application.Pages.UpdatePage;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api")]
[Tags("Pages")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class PagesController(ISender sender) : ControllerBase
{
    [HttpGet("notebooks/{notebookId:guid}/tree")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType<IReadOnlyList<PageTreeNodeResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<IReadOnlyList<PageTreeNodeResponse>>> Tree(
        Guid notebookId,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) =>
        sender
            .Send(new GetNotebookPageTreeQuery(notebookId, string.IsNullOrWhiteSpace(code) ? null : code), cancellationToken)
            .ToActionResult(this);

    [HttpPost("notebooks/{notebookId:guid}/pages")]
    [ProducesResponseType<PageResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PageResponse>> Create(Guid notebookId, CreatePageRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreatePageCommand(notebookId, request.Title, request.ParentId, request.Kind, request.Slug, request.AfterPageId),
            cancellationToken
        );

        return result.Error is { } error
            ? this.ToProblem(error)
            : CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

    [HttpGet("notebooks/{notebookId:guid}/pages/trash")]
    [ProducesResponseType<PagedResponse<TrashedPageResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PagedResponse<TrashedPageResponse>>> ListTrash(
        Guid notebookId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagePaging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ListTrashedPagesQuery(notebookId, page, pageSize), cancellationToken).ToActionResult(this);

    [HttpGet("notebooks/by-url/{userName}/{notebookSlug}/pages/{pageSlug}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<PageResponse>> GetByUrl(
        string userName,
        string notebookSlug,
        string pageSlug,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) =>
        sender
            .Send(new GetPageByUrlQuery(userName, notebookSlug, pageSlug, string.IsNullOrWhiteSpace(code) ? null : code), cancellationToken)
            .ToActionResult(this);

    [HttpGet("pages/{id:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<PageResponse>> Get(
        Guid id,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) => sender.Send(new GetPageQuery(id, string.IsNullOrWhiteSpace(code) ? null : code), cancellationToken).ToActionResult(this);

    [HttpPut("pages/{id:guid}")]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PageResponse>> Update(Guid id, UpdatePageRequest request, CancellationToken cancellationToken) =>
        sender.Send(new UpdatePageCommand(id, request.Title, request.IsArchived), cancellationToken).ToActionResult(this);

    [HttpPut("pages/{id:guid}/slug")]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PageResponse>> ChangeSlug(Guid id, ChangePageSlugRequest request, CancellationToken cancellationToken) =>
        sender.Send(new ChangePageSlugCommand(id, request.Slug), cancellationToken).ToActionResult(this);

    [HttpPost("pages/{id:guid}/move")]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PageResponse>> Move(Guid id, MovePageRequest request, CancellationToken cancellationToken) =>
        sender.Send(new MovePageCommand(id, request.ParentId, request.AfterPageId), cancellationToken).ToActionResult(this);

    [HttpPost("pages/{id:guid}/trash")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Trash(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new TrashPageCommand(id), cancellationToken).ToActionResult(this);

    [HttpPost("pages/{id:guid}/restore")]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PageResponse>> Restore(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new RestorePageCommand(id), cancellationToken).ToActionResult(this);

    [HttpDelete("pages/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new DeletePageCommand(id), cancellationToken).ToActionResult(this);
}
