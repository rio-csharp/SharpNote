using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.AcceptNotebookInvitation;
using SharpNote.Application.Notebooks.ChangeNotebookVisibility;
using SharpNote.Application.Notebooks.CreateNotebook;
using SharpNote.Application.Notebooks.DeleteNotebook;
using SharpNote.Application.Notebooks.DisableNotebookAccessCode;
using SharpNote.Application.Notebooks.GetNotebook;
using SharpNote.Application.Notebooks.GetNotebookAccessCode;
using SharpNote.Application.Notebooks.GetNotebookByUrl;
using SharpNote.Application.Notebooks.GetPublicNotebook;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Application.Notebooks.ListNotebookInvitations;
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
using SharpNote.Application.Notebooks.VerifyNotebookAccessCode;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/notebooks")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class NotebooksController(ISender sender) : ControllerBase
{
    public const string CodeHeaderName = "X-Notebook-Code";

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
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> List([FromQuery] string? search = null, [FromQuery] string? sort = null, [FromQuery] int page = 1, [FromQuery] int pageSize = NotebookPaging.DefaultPageSize, CancellationToken cancellationToken = default)
        => sender
            .Send(new ListNotebooksQuery(NotebookListScope.Active, page, pageSize, search, sort), cancellationToken)
            .ToActionResult(this);

    [HttpGet("trash")]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListTrash([FromQuery] string? search = null, [FromQuery] string? sort = null, [FromQuery] int page = 1, [FromQuery] int pageSize = NotebookPaging.DefaultPageSize, CancellationToken cancellationToken = default)
        => sender
            .Send(new ListNotebooksQuery(NotebookListScope.Trash, page, pageSize, search, sort), cancellationToken)
            .ToActionResult(this);

    [HttpGet("shared")]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListShared([FromQuery] string? search = null, [FromQuery] string? sort = null, [FromQuery] int page = 1, [FromQuery] int pageSize = NotebookPaging.DefaultPageSize, CancellationToken cancellationToken = default)
        => sender
            .Send(new ListSharedNotebooksQuery(page, pageSize, search, sort), cancellationToken)
            .ToActionResult(this);

    [HttpGet("shared/invitations")]
    [NoStore]
    [ProducesResponseType<IReadOnlyList<NotebookInvitationResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<IReadOnlyList<NotebookInvitationResponse>>> ListInvitations(CancellationToken cancellationToken)
        => sender
            .Send(new ListNotebookInvitationsQuery(), cancellationToken)
            .ToActionResult(this);

    [HttpPost("{id:guid}/invitations/{invitationId:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> AcceptInvitation(Guid id, Guid invitationId, CancellationToken cancellationToken)
        => sender
            .Send(new AcceptNotebookInvitationCommand(id, invitationId), cancellationToken)
            .ToActionResult(this);

    [HttpGet("public")]
    [AllowAnonymous]
    [NoStore]
    [ProducesResponseType<PagedResponse<NotebookSummaryResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<PagedResponse<NotebookSummaryResponse>>> ListPublic([FromQuery] string? search = null, [FromQuery] string? sort = null, [FromQuery] int page = 1, [FromQuery] int pageSize = NotebookPaging.DefaultPageSize, CancellationToken cancellationToken = default)
        => sender
            .Send(new ListPublicNotebooksQuery(page, pageSize, search, sort), cancellationToken)
            .ToActionResult(this);

    [HttpGet("public/{userName}/{slug}")]
    [AllowAnonymous]
    [NoStore]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<NotebookResponse>> GetPublic(string userName, string slug, CancellationToken cancellationToken)
        => sender
            .Send(new GetPublicNotebookQuery(userName, slug), cancellationToken)
            .ToActionResult(this);

    [HttpGet("by-url/{userName}/{slug}")]
    [AllowAnonymous]
    [NoStore]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType<NotebookReadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<NotebookReadResponse>> GetByUrl(string userName, string slug, CancellationToken cancellationToken)
    {
        var code = Request.Headers[CodeHeaderName].ToString();

        return sender
            .Send(new GetNotebookByUrlQuery(userName, slug, string.IsNullOrWhiteSpace(code) ? null : code), cancellationToken)
            .ToActionResult(this);
    }

    [HttpPost("by-url/{userName}/{slug}/access-code")]
    [AllowAnonymous]
    [NoStore]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<IActionResult> VerifyAccessCode(string userName, string slug, VerifyNotebookAccessCodeRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new VerifyNotebookAccessCodeCommand(userName, slug, request.Code), cancellationToken)
            .ToActionResult(this);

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
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Trash(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new TrashNotebookCommand(id), cancellationToken)
            .ToActionResult(this);

    [HttpPost("{id:guid}/restore")]
    [ProducesResponseType<NotebookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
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
    [NoStore]
    [ProducesResponseType<IReadOnlyList<NotebookShareResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<IReadOnlyList<NotebookShareResponse>>> ListShares(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new ListNotebookSharesQuery(id), cancellationToken)
            .ToActionResult(this);

    [HttpPost("{id:guid}/shares")]
    [ProducesResponseType<NotebookShareResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookShareResponse>> Share(Guid id, ShareNotebookRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new ShareNotebookCommand(id, request.Recipient, request.Role), cancellationToken)
            .ToActionResult(this);

    [HttpDelete("{id:guid}/shares/{recipient}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> RevokeShare(Guid id, string recipient, CancellationToken cancellationToken)
        => sender
            .Send(new RevokeNotebookShareCommand(id, recipient), cancellationToken)
            .ToActionResult(this);

    [HttpGet("{id:guid}/access-code")]
    [NoStore]
    [ProducesResponseType<NotebookAccessCodeStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<NotebookAccessCodeStatusResponse>> GetAccessCode(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new GetNotebookAccessCodeQuery(id), cancellationToken)
            .ToActionResult(this);

    [HttpPost("{id:guid}/access-code")]
    [NoStore]
    [ProducesResponseType<NotebookAccessCodeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookAccessCodeResponse>> IssueAccessCode(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new IssueNotebookAccessCodeCommand(id), cancellationToken)
            .ToActionResult(this);

    [HttpDelete("{id:guid}/access-code")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> DisableAccessCode(Guid id, CancellationToken cancellationToken)
        => sender
            .Send(new DisableNotebookAccessCodeCommand(id), cancellationToken)
            .ToActionResult(this);
}
