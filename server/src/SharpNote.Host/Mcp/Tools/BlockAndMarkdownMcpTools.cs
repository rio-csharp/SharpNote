using System.ComponentModel;
using MediatR;
using ModelContextProtocol.Server;
using SharpNote.Application.Blocks.ApplyBlockOps;
using SharpNote.Application.Blocks.ExportPageMarkdown;
using SharpNote.Application.Blocks.ImportPageMarkdown;
using SharpNote.Application.Blocks.ListPageBlocks;

namespace SharpNote.Host.Mcp.Tools;

[McpServerToolType]
public sealed class BlockAndMarkdownMcpTools(ISender sender, IHttpContextAccessor httpContextAccessor)
{
    [McpServerTool(Name = "export_page_markdown", ReadOnly = true, Idempotent = true)]
    [Description("Read a page's full content formatted as Markdown.")]
    public async Task<string> ExportPageMarkdown(Guid pageId, string? accessCode = null, CancellationToken cancellationToken = default)
    {
        var exported = McpExecution.Unwrap(await sender.Send(new ExportPageMarkdownQuery(pageId, accessCode), cancellationToken));
        return exported.Markdown;
    }

    [McpServerTool(Name = "import_page_markdown")]
    [Description("Write Markdown content to a page. Supports mode='replace' (default) or mode='append'.")]
    public async Task<string> ImportPageMarkdown(
        Guid pageId,
        [Description("Markdown text to import.")] string markdown,
        [Description("Import mode: 'replace' (overwrite all blocks) or 'append' (add to end).")] string mode = MarkdownImportModes.Replace,
        CancellationToken cancellationToken = default
    )
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        var normalizedMode = string.IsNullOrWhiteSpace(mode) ? MarkdownImportModes.Replace : mode.Trim().ToLowerInvariant();
        return McpExecution.UnwrapToJson(
            await sender.Send(new ImportPageMarkdownCommand(pageId, markdown, normalizedMode), cancellationToken)
        );
    }

    [McpServerTool(Name = "list_page_blocks", ReadOnly = true, Idempotent = true)]
    [Description("List all structured blocks on a page (for fine-grained block editing).")]
    public async Task<string> ListPageBlocks(Guid pageId, string? accessCode = null, CancellationToken cancellationToken = default) =>
        McpExecution.UnwrapToJson(await sender.Send(new ListPageBlocksQuery(pageId, accessCode), cancellationToken));

    [McpServerTool(Name = "apply_block_ops")]
    [Description("Apply a batch of low-level block operations (insert, update, move, delete) to a page.")]
    public async Task<string> ApplyBlockOps(
        Guid pageId,
        [Description("List of block operations to apply atomically.")] IReadOnlyList<BlockOpRequest> ops,
        CancellationToken cancellationToken = default
    )
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new ApplyBlockOpsCommand(pageId, ops), cancellationToken));
    }
}
