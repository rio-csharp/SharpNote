using System.ComponentModel;
using ModelContextProtocol.Server;
using SharpNote.Application.Blocks.ExportPageMarkdown;
using SharpNote.Application.Blocks.ListPageBlocks;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ListNotebooks;
using SharpNote.Application.Pages.GetNotebookPageTree;
using SharpNote.Application.Tools;

namespace SharpNote.Host.Mcp.Resources;

[McpServerResourceType]
public sealed class SharpNoteMcpResources(ISender sender)
{
    [McpServerResource(UriTemplate = "sharpnote://notebooks", Name = "My Notebooks", MimeType = "application/json")]
    [Description("List of the authenticated user's active notebooks.")]
    public async Task<string> ListNotebooks(CancellationToken cancellationToken) =>
        ToolExecution.UnwrapToJson(
            await sender.Send(new ListNotebooksQuery(NotebookListScope.Active, 1, 100, null, null), cancellationToken)
        );

    [McpServerResource(UriTemplate = "sharpnote://notebooks/{notebookId}/tree", Name = "Notebook Page Tree", MimeType = "application/json")]
    [Description("Hierarchical page tree of a notebook.")]
    public async Task<string> GetNotebookTree(Guid notebookId, CancellationToken cancellationToken) =>
        ToolExecution.UnwrapToJson(await sender.Send(new GetNotebookPageTreeQuery(notebookId, null), cancellationToken));

    [McpServerResource(UriTemplate = "sharpnote://pages/{pageId}/markdown", Name = "Page Markdown", MimeType = "text/markdown")]
    [Description("Full Markdown content of a SharpNote page.")]
    public async Task<string> GetPageMarkdown(Guid pageId, CancellationToken cancellationToken)
    {
        var exported = ToolExecution.Unwrap(await sender.Send(new ExportPageMarkdownQuery(pageId, null), cancellationToken));
        return exported.Markdown;
    }

    [McpServerResource(UriTemplate = "sharpnote://pages/{pageId}/blocks", Name = "Page Blocks", MimeType = "application/json")]
    [Description("Structured block list of a SharpNote page.")]
    public async Task<string> GetPageBlocks(Guid pageId, CancellationToken cancellationToken) =>
        ToolExecution.UnwrapToJson(await sender.Send(new ListPageBlocksQuery(pageId, null), cancellationToken));
}
