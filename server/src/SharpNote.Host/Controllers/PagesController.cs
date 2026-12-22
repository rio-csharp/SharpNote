using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.ChangePageIcon;
using SharpNote.Application.Pages.ChangePageSlug;
using SharpNote.Application.Pages.ChangePageTitle;
using SharpNote.Application.Pages.CreatePage;
using SharpNote.Application.Pages.DeletePage;
using SharpNote.Application.Pages.GetNotebookPageTree;
using SharpNote.Application.Pages.GetPage;
using SharpNote.Application.Pages.GetPageByUrl;
using SharpNote.Application.Pages.ListTrashedPages;
using SharpNote.Application.Pages.MovePage;
using SharpNote.Application.Pages.RestorePage;
using SharpNote.Application.Pages.TrashPage;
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
    [ProducesResponseType<IReadOnlyList<PageTreeNodeResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<IReadOnlyList<PageTreeNodeResponse>>> Tree(
        Guid notebookId,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) => sender.Send(new GetNotebookPageTreeQuery(notebookId, code), cancellationToken).ToActionResult(this);

    [HttpPost("notebooks/{notebookId:guid}/pages")]
    [ProducesResponseType<PageResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PageResponse>> Create(Guid notebookId, CreatePageRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreatePageCommand(notebookId, request.Title, request.ParentId, request.Icon, request.Slug, request.AfterPageId),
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
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ListTrashedPagesQuery(notebookId, page, pageSize), cancellationToken).ToActionResult(this);

    [HttpGet("notebooks/by-url/{userName}/{notebookSlug}/pages/{pageSlug}")]
    [AllowAnonymous]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<PageResponse>> GetByUrl(
        string userName,
        string notebookSlug,
        string pageSlug,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) => sender.Send(new GetPageByUrlQuery(userName, notebookSlug, pageSlug, code), cancellationToken).ToActionResult(this);

    [HttpGet("pages/{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<PageResponse>> Get(
        Guid id,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) => sender.Send(new GetPageQuery(id, code), cancellationToken).ToActionResult(this);

    [HttpPut("pages/{id:guid}/title")]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PageResponse>> ChangeTitle(Guid id, ChangePageTitleRequest request, CancellationToken cancellationToken) =>
        sender.Send(new ChangePageTitleCommand(id, request.Title), cancellationToken).ToActionResult(this);

    [HttpPut("pages/{id:guid}/icon")]
    [ProducesResponseType<PageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<PageResponse>> ChangeIcon(Guid id, ChangePageIconRequest request, CancellationToken cancellationToken) =>
        sender.Send(new ChangePageIconCommand(id, request.Icon), cancellationToken).ToActionResult(this);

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
    public Task<IActionResult> Delete(
        Guid id,
        [FromQuery] DateTimeOffset? expectedTrashedAtUtc = null,
        CancellationToken cancellationToken = default
    )
    {
        if (expectedTrashedAtUtc is null)
        {
            return Task.FromResult<IActionResult>(
                this.ToProblem(
                    SharpNote.Application.Common.Errors.Error.Validation(
                        "page_expected_trashed_at_required",
                        "The 'expectedTrashedAtUtc' query parameter is required."
                    )
                )
            );
        }

        return sender.Send(new DeletePageCommand(id, expectedTrashedAtUtc.Value), cancellationToken).ToActionResult(this);
    }
}
