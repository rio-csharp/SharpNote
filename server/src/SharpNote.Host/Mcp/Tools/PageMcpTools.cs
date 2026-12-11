using System.ComponentModel;
using MediatR;
using ModelContextProtocol.Server;
using SharpNote.Application.Common;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.ChangePageSlug;
using SharpNote.Application.Pages.CreatePage;
using SharpNote.Application.Pages.DeletePage;
using SharpNote.Application.Pages.GetNotebookPageTree;
using SharpNote.Application.Pages.GetPage;
using SharpNote.Application.Pages.GetPageByUrl;
using SharpNote.Application.Pages.ListTrashedPages;
using SharpNote.Application.Pages.MovePage;
using SharpNote.Application.Pages.RestorePage;
using SharpNote.Application.Pages.TrashPage;
using SharpNote.Application.Pages.UpdatePage;

namespace SharpNote.Host.Mcp.Tools;

[McpServerToolType]
public sealed class PageMcpTools(ISender sender, IHttpContextAccessor httpContextAccessor)
{
    [McpServerTool(Name = "get_notebook_page_tree", ReadOnly = true, Idempotent = true)]
    [Description("Get the hierarchical page tree for a notebook.")]
    public async Task<string> GetNotebookPageTree(
        Guid notebookId,
        string? accessCode = null,
        CancellationToken cancellationToken = default
    ) => McpExecution.UnwrapToJson(await sender.Send(new GetNotebookPageTreeQuery(notebookId, accessCode), cancellationToken));

    [McpServerTool(Name = "get_page", ReadOnly = true, Idempotent = true)]
    [Description("Get a page's metadata by ID.")]
    public async Task<string> GetPage(Guid pageId, string? accessCode = null, CancellationToken cancellationToken = default) =>
        McpExecution.UnwrapToJson(await sender.Send(new GetPageQuery(pageId, accessCode), cancellationToken));

    [McpServerTool(Name = "get_page_by_url", ReadOnly = true, Idempotent = true)]
    [Description("Get a page's metadata by owner username, notebook slug, and page slug.")]
    public async Task<string> GetPageByUrl(
        string userName,
        string notebookSlug,
        string pageSlug,
        string? accessCode = null,
        CancellationToken cancellationToken = default
    ) =>
        McpExecution.UnwrapToJson(
            await sender.Send(new GetPageByUrlQuery(userName, notebookSlug, pageSlug, accessCode), cancellationToken)
        );

    [McpServerTool(Name = "create_page")]
    [Description("Create a new document or folder inside a notebook.")]
    public async Task<string> CreatePage(
        Guid notebookId,
        [Description("Page title.")] string title,
        [Description("Optional parent page ID.")] Guid? parentId = null,
        [Description($"Page kind: '{PageKindNames.Document}' or '{PageKindNames.Folder}'. Defaults to '{PageKindNames.Document}'.")]
            string? kind = null,
        [Description("Optional URL slug.")] string? slug = null,
        [Description("Optional sibling page ID to insert after.")] Guid? afterPageId = null,
        CancellationToken cancellationToken = default
    )
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(
            await sender.Send(new CreatePageCommand(notebookId, title, parentId, kind, slug, afterPageId), cancellationToken)
        );
    }

    [McpServerTool(Name = "update_page")]
    [Description("Update a page's title and/or archived state.")]
    public async Task<string> UpdatePage(Guid pageId, string title, bool? isArchived = null, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new UpdatePageCommand(pageId, title, isArchived), cancellationToken));
    }

    [McpServerTool(Name = "change_page_slug")]
    [Description("Change a page's URL slug.")]
    public async Task<string> ChangePageSlug(Guid pageId, string slug, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new ChangePageSlugCommand(pageId, slug), cancellationToken));
    }

    [McpServerTool(Name = "move_page")]
    [Description("Move a page under a new parent and/or after a specific sibling page.")]
    public async Task<string> MovePage(
        Guid pageId,
        Guid? parentId = null,
        Guid? afterPageId = null,
        CancellationToken cancellationToken = default
    )
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new MovePageCommand(pageId, parentId, afterPageId), cancellationToken));
    }

    [McpServerTool(Name = "list_trashed_pages", ReadOnly = true, Idempotent = true)]
    [Description("List trashed pages in a notebook.")]
    public async Task<string> ListTrashedPages(
        Guid notebookId,
        int page = 1,
        int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => McpExecution.UnwrapToJson(await sender.Send(new ListTrashedPagesQuery(notebookId, page, pageSize), cancellationToken));

    [McpServerTool(Name = "trash_page", Destructive = true)]
    [Description("Move a page (and its children) to the trash.")]
    public async Task<string> TrashPage(Guid pageId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapUnit(await sender.Send(new TrashPageCommand(pageId), cancellationToken), "Page moved to trash.");
    }

    [McpServerTool(Name = "restore_page")]
    [Description("Restore a trashed page.")]
    public async Task<string> RestorePage(Guid pageId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new RestorePageCommand(pageId), cancellationToken));
    }

    [McpServerTool(Name = "delete_page", Destructive = true)]
    [Description("Permanently delete a trashed page.")]
    public async Task<string> DeletePage(Guid pageId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapUnit(await sender.Send(new DeletePageCommand(pageId), cancellationToken), "Page deleted.");
    }
}
