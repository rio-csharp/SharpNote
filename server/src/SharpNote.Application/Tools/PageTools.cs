using System.ComponentModel;
using SharpNote.Application.Ai;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.ChangePageIcon;
using SharpNote.Application.Pages.ChangePageSlug;
using SharpNote.Application.Pages.ChangePageTitle;
using SharpNote.Application.Pages.CreatePage;
using SharpNote.Application.Pages.GetNotebookPageTree;
using SharpNote.Application.Pages.GetPage;
using SharpNote.Application.Pages.GetPageByUrl;
using SharpNote.Application.Pages.ListTrashedPages;
using SharpNote.Application.Pages.MovePage;
using SharpNote.Application.Pages.RestorePage;
using SharpNote.Application.Pages.TrashPage;

namespace SharpNote.Application.Tools;

[SharpNoteToolType]
public sealed class PageTools(ISender sender, IToolScopeAccessor scopeAccessor)
{
    [SharpNoteTool(Name = "get_notebook_page_tree", ReadOnly = true, Idempotent = true)]
    [Description("Get the hierarchical page tree for a notebook.")]
    public async Task<string> GetNotebookPageTree(
        Guid notebookId,
        string? accessCode = null,
        CancellationToken cancellationToken = default
    ) => ToolExecution.UnwrapToJson(await sender.Send(new GetNotebookPageTreeQuery(notebookId, accessCode), cancellationToken));

    [SharpNoteTool(Name = "get_page", ReadOnly = true, Idempotent = true)]
    [Description("Get a page's metadata by ID.")]
    public async Task<string> GetPage(Guid pageId, string? accessCode = null, CancellationToken cancellationToken = default) =>
        ToolExecution.UnwrapToJson(await sender.Send(new GetPageQuery(pageId, accessCode), cancellationToken));

    [SharpNoteTool(Name = "get_page_by_url", ReadOnly = true, Idempotent = true)]
    [Description("Get a page's metadata by owner username, notebook slug, and page slug.")]
    public async Task<string> GetPageByUrl(
        string userName,
        string notebookSlug,
        string pageSlug,
        string? accessCode = null,
        CancellationToken cancellationToken = default
    ) =>
        ToolExecution.UnwrapToJson(
            await sender.Send(new GetPageByUrlQuery(userName, notebookSlug, pageSlug, accessCode), cancellationToken)
        );

    [SharpNoteTool(Name = "create_page", RequiredMode = AiPermissionMode.Write)]
    [Description("Create a new page inside a notebook.")]
    public async Task<string> CreatePage(
        Guid notebookId,
        [Description("Page title.")] string title,
        [Description("Optional parent page ID.")] Guid? parentId = null,
        [Description("Optional single emoji icon.")] string? icon = null,
        [Description("Optional URL slug.")] string? slug = null,
        [Description("Optional sibling page ID to insert after.")] Guid? afterPageId = null,
        CancellationToken cancellationToken = default
    )
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(
            await sender.Send(new CreatePageCommand(notebookId, title, parentId, icon, slug, afterPageId), cancellationToken)
        );
    }

    [SharpNoteTool(Name = "change_page_title", RequiredMode = AiPermissionMode.Write)]
    [Description("Change a page's title.")]
    public async Task<string> ChangePageTitle(Guid pageId, string title, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new ChangePageTitleCommand(pageId, title), cancellationToken));
    }

    [SharpNoteTool(Name = "change_page_icon", RequiredMode = AiPermissionMode.Write)]
    [Description("Set, replace, or clear a page's single emoji icon. Pass null to clear it.")]
    public async Task<string> ChangePageIcon(Guid pageId, string? icon, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new ChangePageIconCommand(pageId, icon), cancellationToken));
    }

    [SharpNoteTool(Name = "change_page_slug", RequiredMode = AiPermissionMode.Write)]
    [Description("Change a page's URL slug.")]
    public async Task<string> ChangePageSlug(Guid pageId, string slug, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new ChangePageSlugCommand(pageId, slug), cancellationToken));
    }

    [SharpNoteTool(Name = "move_page", RequiredMode = AiPermissionMode.Write)]
    [Description("Move a page under a parent page (or null for root) and after a sibling page (or null for first).")]
    public async Task<string> MovePage(Guid pageId, Guid? parentId, Guid? afterPageId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new MovePageCommand(pageId, parentId, afterPageId), cancellationToken));
    }

    [SharpNoteTool(Name = "list_trashed_pages", ReadOnly = true, Idempotent = true)]
    [Description("List trashed page entries in a notebook.")]
    public async Task<string> ListTrashedPages(
        Guid notebookId,
        int page = 1,
        int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => ToolExecution.UnwrapToJson(await sender.Send(new ListTrashedPagesQuery(notebookId, page, pageSize), cancellationToken));

    [SharpNoteTool(Name = "trash_page", Destructive = true, RequiredMode = AiPermissionMode.Write)]
    [Description("Move a page (and its active descendants) to the trash.")]
    public async Task<string> TrashPage(Guid pageId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapUnit(await sender.Send(new TrashPageCommand(pageId), cancellationToken), "Page moved to trash.");
    }

    [SharpNoteTool(Name = "restore_page", RequiredMode = AiPermissionMode.Write)]
    [Description("Restore a trashed page entry to the end of the notebook root.")]
    public async Task<string> RestorePage(Guid pageId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new RestorePageCommand(pageId), cancellationToken));
    }
}
