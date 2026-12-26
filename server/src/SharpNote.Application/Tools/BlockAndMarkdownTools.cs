using System.ComponentModel;
using SharpNote.Application.Ai;
using SharpNote.Application.Blocks.ApplyBlockOps;
using SharpNote.Application.Blocks.ExportPageMarkdown;
using SharpNote.Application.Blocks.ExportPageNative;
using SharpNote.Application.Blocks.ImportPageMarkdown;
using SharpNote.Application.Blocks.ImportPageNative;
using SharpNote.Application.Blocks.ListPageBlocks;
using SharpNote.Application.Blocks.Native;
using SharpNote.Application.Blocks.Shared;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Tools;

[SharpNoteToolType]
public sealed class BlockAndMarkdownTools(ISender sender, IToolScopeAccessor scopeAccessor)
{
    [SharpNoteTool(Name = "export_page_markdown", ReadOnly = true, Idempotent = true)]
    [Description("Read a page's full content formatted as Markdown.")]
    public async Task<string> ExportPageMarkdown(Guid pageId, string? accessCode = null, CancellationToken cancellationToken = default)
    {
        var exported = ToolExecution.Unwrap(await sender.Send(new ExportPageMarkdownQuery(pageId, accessCode), cancellationToken));
        return exported.Markdown;
    }

    [SharpNoteTool(Name = "import_page_markdown", RequiredMode = AiPermissionMode.Write)]
    [Description("Write Markdown content to a page. Supports mode='replace' (default) or mode='append'.")]
    public async Task<string> ImportPageMarkdown(
        Guid pageId,
        [Description("Markdown text to import.")] string markdown,
        [Description("Import mode: 'replace' (overwrite all blocks) or 'append' (add to end).")] string mode = BlockImportModes.Replace,
        CancellationToken cancellationToken = default
    )
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        var normalizedMode = string.IsNullOrWhiteSpace(mode) ? BlockImportModes.Replace : mode.Trim().ToLowerInvariant();
        return ToolExecution.UnwrapToJson(
            await sender.Send(new ImportPageMarkdownCommand(pageId, markdown, normalizedMode), cancellationToken)
        );
    }

    [SharpNoteTool(Name = "get_native_document_schema", ReadOnly = true, Idempotent = true)]
    [Description(
        "Return the SharpNote native JSON document schema, including supported block types, container blocks, and inline marks. Call this before using import_page_native when you need the exact JSON format."
    )]
    public string GetNativeDocumentSchema() => NativeDocument.DescribeSchema();

    [SharpNoteTool(Name = "export_page_native", ReadOnly = true, Idempotent = true)]
    [Description(
        "Read a page's full content as a SharpNote native JSON document. Use this for exact block structure, text color, and highlight marks."
    )]
    public async Task<string> ExportPageNative(Guid pageId, string? accessCode = null, CancellationToken cancellationToken = default) =>
        ToolExecution.Unwrap(await sender.Send(new ExportPageNativeQuery(pageId, accessCode), cancellationToken));

    [SharpNoteTool(Name = "import_page_native", RequiredMode = AiPermissionMode.Write)]
    [Description(
        "Write a SharpNote native JSON document to a page. Supports mode='replace' (default) or mode='append'. Supports text color and highlight marks."
    )]
    public async Task<string> ImportPageNative(
        Guid pageId,
        [Description("SharpNote native JSON document to import.")] string document,
        [Description("Import mode: 'replace' (overwrite all blocks) or 'append' (add to end).")] string mode = BlockImportModes.Replace,
        CancellationToken cancellationToken = default
    )
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        var normalizedMode = string.IsNullOrWhiteSpace(mode) ? BlockImportModes.Replace : mode.Trim().ToLowerInvariant();
        return ToolExecution.UnwrapToJson(
            await sender.Send(new ImportPageNativeCommand(pageId, document, normalizedMode), cancellationToken)
        );
    }

    [SharpNoteTool(Name = "list_page_blocks", ReadOnly = true, Idempotent = true)]
    [Description("List all structured blocks on a page (for fine-grained block editing).")]
    public async Task<string> ListPageBlocks(Guid pageId, string? accessCode = null, CancellationToken cancellationToken = default) =>
        ToolExecution.UnwrapToJson(await sender.Send(new ListPageBlocksQuery(pageId, accessCode), cancellationToken));

    [SharpNoteTool(Name = "apply_block_ops", RequiredMode = AiPermissionMode.Write)]
    [Description("Apply a batch of low-level block operations (insert, update, move, delete) to a page.")]
    public async Task<string> ApplyBlockOps(
        Guid pageId,
        [Description("List of block operations to apply atomically.")] IReadOnlyList<BlockOpRequest> ops,
        CancellationToken cancellationToken = default
    )
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new ApplyBlockOpsCommand(pageId, ops), cancellationToken));
    }
}
