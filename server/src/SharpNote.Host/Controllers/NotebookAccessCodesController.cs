using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.DisableNotebookAccessCode;
using SharpNote.Application.Notebooks.GetNotebookAccessCode;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Application.Notebooks.VerifyNotebookAccessCode;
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
public sealed class NotebookAccessCodesController(ISender sender) : ControllerBase
{
    [HttpPost("by-url/{userName}/{slug}/access-code")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<IActionResult> VerifyAccessCode(
        string userName,
        string slug,
        VerifyNotebookAccessCodeRequest request,
        CancellationToken cancellationToken
    ) => sender.Send(new VerifyNotebookAccessCodeCommand(userName, slug, request.Code), cancellationToken).ToActionResult(this);

    [HttpGet("{id:guid}/access-code")]
    [ProducesResponseType<NotebookAccessCodeStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<NotebookAccessCodeStatusResponse>> GetAccessCode(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new GetNotebookAccessCodeQuery(id), cancellationToken).ToActionResult(this);

    [HttpPost("{id:guid}/access-code")]
    [ProducesResponseType<NotebookAccessCodeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<NotebookAccessCodeResponse>> IssueAccessCode(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new IssueNotebookAccessCodeCommand(id), cancellationToken).ToActionResult(this);

    [HttpDelete("{id:guid}/access-code")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> DisableAccessCode(Guid id, CancellationToken cancellationToken) =>
        sender.Send(new DisableNotebookAccessCodeCommand(id), cancellationToken).ToActionResult(this);
}
