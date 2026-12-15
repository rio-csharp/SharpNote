using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.AcceptNotebookInvitation;
using SharpNote.Application.Notebooks.DeclineNotebookInvitation;
using SharpNote.Application.Notebooks.LeaveSharedNotebook;
using SharpNote.Application.Notebooks.ListNotebookInvitations;
using SharpNote.Application.Notebooks.ListNotebookShares;
using SharpNote.Application.Notebooks.ListSharedNotebooks;
using SharpNote.Application.Notebooks.RevokeNotebookShare;
using SharpNote.Application.Notebooks.ShareNotebook;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/notebooks")]
[Tags("Notebooks")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class NotebookSharesController(ISender sender) : ControllerBase
{
    [HttpGet("shared")]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListShared(
        [FromQuery] string? search = null,
        [FromQuery] string? sort = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ListSharedNotebooksQuery(page, pageSize, search, sort), cancellationToken).ToActionResult(this);

    [HttpGet("shared/invitations")]
    [ProducesResponseType<IReadOnlyList<NotebookInvitationResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<IReadOnlyList<NotebookInvitationResponse>>> ListInvitations(CancellationToken cancellationToken) =>
        sender.Send(new ListNotebookInvitationsQuery(), cancellationToken).ToActionResult(this);

    [HttpPost("{id:guid}/invitations/{invitationId:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> AcceptInvitation(Guid id, Guid invitationId, CancellationToken cancellationToken) =>
        sender.Send(new AcceptNotebookInvitationCommand(id, invitationId), cancellationToken).ToActionResult(this);

    [HttpPost("{id:guid}/invitations/{invitationId:guid}/decline")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> DeclineInvitation(Guid id, Guid invitationId, CancellationToken cancellationToken) =>
        sender.Send(new DeclineNotebookInvitationCommand(id, invitationId), cancellationToken).ToActionResult(this);

    [HttpGet("{id:guid}/shares")]
    [ProducesResponseType<IReadOnlyList<NotebookShareResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<IReadOnlyList<NotebookShareResponse>>> ListShares(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new ListNotebookSharesQuery(id), cancellationToken).ToActionResult(this);

    [HttpPost("{id:guid}/shares")]
    [ProducesResponseType<NotebookShareResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookShareResponse>> Share(Guid id, ShareNotebookRequest request, CancellationToken cancellationToken) =>
        sender.Send(new ShareNotebookCommand(id, request.Recipient, request.Role), cancellationToken).ToActionResult(this);

    [HttpPost("{id:guid}/shares/revoke")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> RevokeShare(Guid id, RevokeNotebookShareRequest request, CancellationToken cancellationToken) =>
        sender.Send(new RevokeNotebookShareCommand(id, request.Recipient), cancellationToken).ToActionResult(this);

    [HttpPost("{id:guid}/shares/leave")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> LeaveShare(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new LeaveSharedNotebookCommand(id), cancellationToken).ToActionResult(this);
}
