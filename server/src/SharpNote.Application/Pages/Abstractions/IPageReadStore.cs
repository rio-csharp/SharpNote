using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Abstractions;

public interface IPageReadStore
{
    Task<Page?> FindByIdAsync(Guid pageId, CancellationToken cancellationToken);

    Task<Page?> FindBySlugAsync(Guid notebookId, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListActiveByNotebookAsync(Guid notebookId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListTrashRootsAsync(Guid notebookId, int skip, int take, CancellationToken cancellationToken);

    Task<int> CountTrashRootsAsync(Guid notebookId, CancellationToken cancellationToken);
}
