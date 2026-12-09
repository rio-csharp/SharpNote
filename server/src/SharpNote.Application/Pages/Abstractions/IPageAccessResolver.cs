using SharpNote.Application.Common;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Application.Pages.Shared;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Abstractions;

public interface IPageAccessResolver
{
    Task<Result<Notebook>> RequireReadNotebookAsync(Guid notebookId, string? code, CancellationToken cancellationToken);

    Task<Result<NotebookGrant>> RequireWriteNotebookAsync(Guid notebookId, CancellationToken cancellationToken, bool lockForUpdate = false);

    Task<Result<Page>> RequireReadPageAsync(Guid pageId, string? code, CancellationToken cancellationToken);

    Task<Result<PageWriteGrant>> RequireWritePageAsync(Guid pageId, CancellationToken cancellationToken, bool lockForUpdate = false);
}
