using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Application.Blocks;
using SharpNote.Application.Blocks.ApplyBlockOps;
using SharpNote.Application.Blocks.ExportPageMarkdown;
using SharpNote.Application.Blocks.ImportPageMarkdown;
using SharpNote.Application.Blocks.ListPageBlocks;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api")]
[Tags("Blocks")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class BlocksController(ISender sender) : ControllerBase
{
    [HttpGet("pages/{pageId:guid}/blocks")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType<IReadOnlyList<BlockResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<IReadOnlyList<BlockResponse>>> List(
        Guid pageId,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) =>
        sender.Send(new ListPageBlocksQuery(pageId, string.IsNullOrWhiteSpace(code) ? null : code), cancellationToken).ToActionResult(this);

    [HttpPost("pages/{pageId:guid}/blocks/batch")]
    [ProducesResponseType<ApplyBlockOpsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<ApplyBlockOpsResponse>> ApplyBatch(
        Guid pageId,
        ApplyBlockOpsRequest request,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ApplyBlockOpsCommand(pageId, request.Ops), cancellationToken).ToActionResult(this);

    [HttpGet("pages/{pageId:guid}/markdown")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterExtensions.NotebookAccessCodePolicy)]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "text/markdown")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ExportMarkdown(
        Guid pageId,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    )
    {
        var result = await sender.Send(
            new ExportPageMarkdownQuery(pageId, string.IsNullOrWhiteSpace(code) ? null : code),
            cancellationToken
        );

        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        Response.Headers.ContentDisposition = $"inline; filename=\"{result.Value!.Slug}.md\"";
        return Content(result.Value.Markdown, "text/markdown; charset=utf-8");
    }

    [HttpPost("pages/{pageId:guid}/markdown")]
    [ProducesResponseType<IReadOnlyList<BlockResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<IReadOnlyList<BlockResponse>>> ImportMarkdown(
        Guid pageId,
        ImportPageMarkdownRequest request,
        CancellationToken cancellationToken = default
    ) =>
        sender
            .Send(
                new ImportPageMarkdownCommand(
                    pageId,
                    request.Markdown,
                    string.IsNullOrWhiteSpace(request.Mode) ? MarkdownImportModes.Replace : request.Mode.Trim().ToLowerInvariant()
                ),
                cancellationToken
            )
            .ToActionResult(this);
}
