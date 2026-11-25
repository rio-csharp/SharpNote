using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ChangeNotebookVisibility;
using SharpNote.Application.Notebooks.CreateNotebook;
using SharpNote.Application.Notebooks.DeleteNotebook;
using SharpNote.Application.Notebooks.GetNotebook;
using SharpNote.Application.Notebooks.GetPublicNotebook;
using SharpNote.Application.Notebooks.ListNotebooks;
using SharpNote.Application.Notebooks.ListNotebookShares;
using SharpNote.Application.Notebooks.ListPublicNotebooks;
using SharpNote.Application.Notebooks.ListSharedNotebooks;
using SharpNote.Application.Notebooks.RenameNotebook;
using SharpNote.Application.Notebooks.RestoreNotebook;
using SharpNote.Application.Notebooks.RevokeNotebookShare;
using SharpNote.Application.Notebooks.ShareNotebook;
using SharpNote.Application.Notebooks.TrashNotebook;
using SharpNote.Application.Notebooks.UpdateNotebook;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/notebooks")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class NotebooksController(ISender sender) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<NotebookResponse>> Create(CreateNotebookRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CreateNotebookCommand(request.Title, request.Description, request.Slug, request.Visibility), cancellationToken);

        return result.Error is { } error
            ? this.ToProblem(error)
            : CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

    [HttpGet]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> List([FromQuery] int page = 1, [FromQuery] int pageSize = NotebookPaging.DefaultPageSize, CancellationToken cancellationToken = default)
        => sender
            .Send(new ListNotebooksQuery(NotebookListScope.Active, page, pageSize), cancellationToken)
            .ToActionResult(this);

    [HttpGet("trash")]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListTrash([FromQuery] int page = 1, [FromQuery] int pageSize = NotebookPaging.DefaultPageSize, CancellationToken cancellationToken = default)
        => sender
            .Send(new ListNotebooksQuery(NotebookListScope.Trash, page, pageSize), cancellationToken)
            .ToActionResult(this);

    [HttpGet("shared")]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListShared([FromQuery] int page = 1, [FromQuery] int pageSize = NotebookPaging.DefaultPageSize, CancellationToken cancellationToken = default)
        => sender
            .Send(new ListSharedNotebooksQuery(page, pageSize), cancellationToken)
            .ToActionResult(this);

    [HttpGet("public")]
    [AllowAnonymous]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListPublic([FromQuery] int page = 1, [FromQuery] int pageSize = NotebookPaging.DefaultPageSize, CancellationToken cancellationToken = default)
    {
        // A catalog entry outlives the visibility change that should have removed it.
        PreventCaching();

        return sender
            .Send(new ListPublicNotebooksQuery(page, pageSize), cancellationToken)
            .ToActionResult(this);
    }

    [HttpGet("public/{userName}/{slug}")]
    [AllowAnonymous]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<NotebookResponse>> GetPublic(string userName, string slug, CancellationToken cancellationToken)
    {
        // Visibility flips under a cached answer, and a cached not-found would keep a later public notebook hidden.
        PreventCaching();

        var result = await sender.Send(new GetPublicNotebookQuery(userName, slug), cancellationToken);

        return result.Error is { } error
            ? this.ToProblem(error)
            : Ok(result.Value);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<NotebookResponse>> Get(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new GetNotebookQuery(id), cancellationToken)
            .ToActionResult(this);

    [HttpPut("{id:guid}")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookResponse>> Update(Guid id, UpdateNotebookRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new UpdateNotebookCommand(id, request.Title, request.Description), cancellationToken)
            .ToActionResult(this);

    [HttpPut("{id:guid}/slug")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookResponse>> Rename(Guid id, RenameNotebookRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new RenameNotebookCommand(id, request.Slug), cancellationToken)
            .ToActionResult(this);

    [HttpPut("{id:guid}/visibility")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookResponse>> ChangeVisibility(Guid id, ChangeNotebookVisibilityRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new ChangeNotebookVisibilityCommand(id, request.Visibility), cancellationToken)
            .ToActionResult(this);

    [HttpPost("{id:guid}/trash")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Trash(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new TrashNotebookCommand(id), cancellationToken)
            .ToActionResult(this);

    [HttpPost("{id:guid}/restore")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<NotebookResponse>> Restore(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new RestoreNotebookCommand(id), cancellationToken)
            .ToActionResult(this);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new DeleteNotebookCommand(id), cancellationToken)
            .ToActionResult(this);

    [HttpGet("{id:guid}/shares")]
    [ProducesResponseType<IReadOnlyList<NotebookShareResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<NotebookShareResponse>>> ListShares(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListNotebookSharesQuery(id), cancellationToken);

        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        PreventCaching();

        return Ok(result.Value);
    }

    [HttpPost("{id:guid}/shares")]
    [ProducesResponseType<NotebookShareResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookShareResponse>> Share(Guid id, ShareNotebookRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new ShareNotebookCommand(id, request.UserName, request.Role), cancellationToken)
            .ToActionResult(this);

    [HttpDelete("{id:guid}/shares/{userName}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> RevokeShare(Guid id, string userName, CancellationToken cancellationToken)
        => sender
            .Send(new RevokeNotebookShareCommand(id, userName), cancellationToken)
            .ToActionResult(this);

    private void PreventCaching()
    {
        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        Response.Headers.Pragma = "no-cache";
    }
}
