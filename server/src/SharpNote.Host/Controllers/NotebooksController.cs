using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ChangeNotebookVisibility;
using SharpNote.Application.Notebooks.CreateNotebook;
using SharpNote.Application.Notebooks.DeleteNotebook;
using SharpNote.Application.Notebooks.GetNotebook;
using SharpNote.Application.Notebooks.ListNotebooks;
using SharpNote.Application.Notebooks.RenameNotebook;
using SharpNote.Application.Notebooks.RestoreNotebook;
using SharpNote.Application.Notebooks.SetNotebookPin;
using SharpNote.Application.Notebooks.TrashNotebook;
using SharpNote.Application.Notebooks.UpdateNotebook;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/notebooks")]
[Tags("Notebooks")]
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
        var result = await sender.Send(
            new CreateNotebookCommand(request.Title, request.Description, request.Icon, request.Slug),
            cancellationToken
        );

        return result.Error is { } error
            ? this.ToProblem(error)
            : CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

    [HttpGet]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> List(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ListNotebooksQuery(NotebookListScope.Active, page, pageSize, search), cancellationToken).ToActionResult(this);

    [HttpGet("trash")]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListTrash(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ListNotebooksQuery(NotebookListScope.Trash, page, pageSize, search), cancellationToken).ToActionResult(this);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<NotebookReadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<NotebookReadResponse>> Get(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new GetNotebookQuery(id), cancellationToken).ToActionResult(this);

    [HttpPut("{id:guid}")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookResponse>> Update(Guid id, UpdateNotebookRequest request, CancellationToken cancellationToken) =>
        sender
            .Send(new UpdateNotebookCommand(id, request.Title, request.Description, request.Icon), cancellationToken)
            .ToActionResult(this);

    [HttpPut("{id:guid}/slug")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookResponse>> Rename(Guid id, RenameNotebookRequest request, CancellationToken cancellationToken) =>
        sender.Send(new RenameNotebookCommand(id, request.Slug), cancellationToken).ToActionResult(this);

    [HttpPut("{id:guid}/visibility")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookResponse>> ChangeVisibility(
        Guid id,
        ChangeNotebookVisibilityRequest request,
        CancellationToken cancellationToken
    ) => sender.Send(new ChangeNotebookVisibilityCommand(id, request.Visibility), cancellationToken).ToActionResult(this);

    [HttpPut("{id:guid}/pin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> SetPin(Guid id, SetNotebookPinRequest request, CancellationToken cancellationToken) =>
        sender.Send(new SetNotebookPinCommand(id, request.IsPinned), cancellationToken).ToActionResult(this);

    [HttpPost("{id:guid}/trash")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Trash(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new TrashNotebookCommand(id), cancellationToken).ToActionResult(this);

    [HttpPost("{id:guid}/restore")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookResponse>> Restore(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new RestoreNotebookCommand(id), cancellationToken).ToActionResult(this);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new DeleteNotebookCommand(id), cancellationToken).ToActionResult(this);
}
