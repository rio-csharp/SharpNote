using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Blocks;
using SharpNote.Application.Blocks.ApplyBlockOps;
using SharpNote.Application.Blocks.ExportPageMarkdown;
using SharpNote.Application.Blocks.ExportPageNative;
using SharpNote.Application.Blocks.ImportPageMarkdown;
using SharpNote.Application.Blocks.ImportPageNative;
using SharpNote.Application.Blocks.ListPageBlocks;
using SharpNote.Application.Blocks.Native;
using SharpNote.Application.Common.Messaging;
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
    [ProducesResponseType<IReadOnlyList<BlockResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<IReadOnlyList<BlockResponse>>> List(
        Guid pageId,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ListPageBlocksQuery(pageId, code), cancellationToken).ToActionResult(this);

    [HttpPost("pages/{pageId:guid}/blocks/batch")]
    [ProducesResponseType<ApplyBlockOpsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<ApplyBlockOpsResponse>> ApplyBatch(
        Guid pageId,
        ApplyBlockOpsRequest request,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ApplyBlockOpsCommand(pageId, request.Ops), cancellationToken).ToActionResult(this);

    [HttpGet("pages/{pageId:guid}/native")]
    [AllowAnonymous]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ExportNative(
        Guid pageId,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    )
    {
        var result = await sender.Send(new ExportPageNativeQuery(pageId, code), cancellationToken);
        if (result.Error is { } error)
            return this.ToProblem(error);
        return Content(result.Value!, "application/json; charset=utf-8");
    }

    [HttpPost("pages/{pageId:guid}/native")]
    [RequestSizeLimit(NativeDocument.MaxRequestSizeBytes)]
    [ProducesResponseType<IReadOnlyList<BlockResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<IReadOnlyList<BlockResponse>>> ImportNative(
        Guid pageId,
        ImportPageNativeRequest request,
        CancellationToken cancellationToken = default
    ) => sender.Send(new ImportPageNativeCommand(pageId, request.Document, request.Mode), cancellationToken).ToActionResult(this);

    [HttpGet("pages/{pageId:guid}/markdown")]
    [AllowAnonymous]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "text/markdown")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ExportMarkdown(
        Guid pageId,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    )
    {
        var result = await sender.Send(new ExportPageMarkdownQuery(pageId, code), cancellationToken);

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
