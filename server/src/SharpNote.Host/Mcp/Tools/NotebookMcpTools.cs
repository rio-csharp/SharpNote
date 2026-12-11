using System.ComponentModel;
using MediatR;
using ModelContextProtocol.Server;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ChangeNotebookVisibility;
using SharpNote.Application.Notebooks.CreateNotebook;
using SharpNote.Application.Notebooks.DeleteNotebook;
using SharpNote.Application.Notebooks.GetNotebook;
using SharpNote.Application.Notebooks.GetNotebookByUrl;
using SharpNote.Application.Notebooks.ListNotebooks;
using SharpNote.Application.Notebooks.ListPublicNotebooks;
using SharpNote.Application.Notebooks.ListSharedNotebooks;
using SharpNote.Application.Notebooks.RenameNotebook;
using SharpNote.Application.Notebooks.RestoreNotebook;
using SharpNote.Application.Notebooks.TrashNotebook;
using SharpNote.Application.Notebooks.UpdateNotebook;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Host.Mcp.Tools;

[McpServerToolType]
public sealed class NotebookMcpTools(ISender sender, IHttpContextAccessor httpContextAccessor)
{
    [McpServerTool(Name = "list_notebooks", ReadOnly = true, Idempotent = true)]
    [Description("List the current user's active notebooks with optional search, sort, and pagination.")]
    public async Task<string> ListNotebooks(
        [Description("Optional title/description filter.")] string? search = null,
        [Description(
            $"Sort by last update ('{NotebookSortNames.UpdatedDesc}', default), creation date ('{NotebookSortNames.CreatedDesc}'), or title ('{NotebookSortNames.TitleAsc}')."
        )]
            string? sort = null,
        [Description("1-based page number.")] int page = 1,
        [Description("Page size.")] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) =>
        McpExecution.UnwrapToJson(
            await sender.Send(new ListNotebooksQuery(NotebookListScope.Active, page, pageSize, search, sort), cancellationToken)
        );

    [McpServerTool(Name = "list_trashed_notebooks", ReadOnly = true, Idempotent = true)]
    [Description("List the current user's trashed notebooks.")]
    public async Task<string> ListTrashedNotebooks(
        string? search = null,
        string? sort = null,
        int page = 1,
        int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) =>
        McpExecution.UnwrapToJson(
            await sender.Send(new ListNotebooksQuery(NotebookListScope.Trash, page, pageSize, search, sort), cancellationToken)
        );

    [McpServerTool(Name = "list_shared_notebooks", ReadOnly = true, Idempotent = true)]
    [Description("List notebooks shared with the current user.")]
    public async Task<string> ListSharedNotebooks(
        string? search = null,
        string? sort = null,
        int page = 1,
        int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => McpExecution.UnwrapToJson(await sender.Send(new ListSharedNotebooksQuery(page, pageSize, search, sort), cancellationToken));

    [McpServerTool(Name = "list_public_notebooks", ReadOnly = true, Idempotent = true)]
    [Description("List public notebooks.")]
    public async Task<string> ListPublicNotebooks(
        string? search = null,
        string? sort = null,
        int page = 1,
        int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default
    ) => McpExecution.UnwrapToJson(await sender.Send(new ListPublicNotebooksQuery(page, pageSize, search, sort), cancellationToken));

    [McpServerTool(Name = "get_notebook", ReadOnly = true, Idempotent = true)]
    [Description("Get a notebook's details by ID.")]
    public async Task<string> GetNotebook(Guid notebookId, CancellationToken cancellationToken = default) =>
        McpExecution.UnwrapToJson(await sender.Send(new GetNotebookQuery(notebookId), cancellationToken));

    [McpServerTool(Name = "get_notebook_by_url", ReadOnly = true, Idempotent = true)]
    [Description("Get a notebook by owner username and slug.")]
    public async Task<string> GetNotebookByUrl(
        string userName,
        string slug,
        string? accessCode = null,
        CancellationToken cancellationToken = default
    ) => McpExecution.UnwrapToJson(await sender.Send(new GetNotebookByUrlQuery(userName, slug, accessCode), cancellationToken));

    [McpServerTool(Name = "create_notebook")]
    [Description("Create a new notebook.")]
    public async Task<string> CreateNotebook(
        [Description("Notebook title.")] string title,
        [Description("URL slug (lowercase letters, digits, single dashes).")] string slug,
        [Description("Optional description.")] string? description = null,
        [Description("Visibility: 'private' or 'public'. Defaults to 'private'.")] string? visibility = null,
        CancellationToken cancellationToken = default
    )
    {
        if (NotebookVisibilityNames.TryParse(visibility, out var requestedVisibility) && requestedVisibility == NotebookVisibility.Public)
        {
            McpExecution.RequireManageScope(httpContextAccessor);
        }
        else
        {
            McpExecution.RequireWriteScope(httpContextAccessor);
        }

        return McpExecution.UnwrapToJson(
            await sender.Send(new CreateNotebookCommand(title, description, slug, visibility), cancellationToken)
        );
    }

    [McpServerTool(Name = "update_notebook")]
    [Description("Update a notebook's title and description.")]
    public async Task<string> UpdateNotebook(
        Guid notebookId,
        string title,
        string? description = null,
        CancellationToken cancellationToken = default
    )
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new UpdateNotebookCommand(notebookId, title, description), cancellationToken));
    }

    [McpServerTool(Name = "change_notebook_slug")]
    [Description("Change a notebook's URL slug. Use update_notebook to edit its title or description.")]
    public async Task<string> ChangeNotebookSlug(
        Guid notebookId,
        [Description("New URL slug (lowercase letters, digits, single dashes).")] string slug,
        CancellationToken cancellationToken = default
    )
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new RenameNotebookCommand(notebookId, slug), cancellationToken));
    }

    [McpServerTool(Name = "change_notebook_visibility")]
    [Description("Change a notebook's visibility ('private' or 'public').")]
    public async Task<string> ChangeNotebookVisibility(Guid notebookId, string visibility, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new ChangeNotebookVisibilityCommand(notebookId, visibility), cancellationToken));
    }

    [McpServerTool(Name = "trash_notebook", Destructive = true)]
    [Description("Move a notebook to the trash (revokes shares and access codes).")]
    public async Task<string> TrashNotebook(Guid notebookId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapUnit(
            await sender.Send(new TrashNotebookCommand(notebookId), cancellationToken),
            "Notebook moved to trash."
        );
    }

    [McpServerTool(Name = "restore_notebook")]
    [Description("Restore a trashed notebook.")]
    public async Task<string> RestoreNotebook(Guid notebookId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new RestoreNotebookCommand(notebookId), cancellationToken));
    }

    [McpServerTool(Name = "delete_notebook", Destructive = true)]
    [Description("Permanently delete a trashed notebook.")]
    public async Task<string> DeleteNotebook(Guid notebookId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapUnit(await sender.Send(new DeleteNotebookCommand(notebookId), cancellationToken), "Notebook deleted.");
    }
}
