using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Abstractions;

public interface IPageRepository
{
    Task<Guid?> FindNotebookIdAsync(Guid pageId, CancellationToken cancellationToken);

    Task<Page?> FindByIdAsync(Guid pageId, CancellationToken cancellationToken);

    Task<Page?> FindBySlugAsync(Guid notebookId, string slug, CancellationToken cancellationToken);

    Task<bool> SlugExistsAsync(Guid notebookId, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListSlugsStartingWithAsync(Guid notebookId, string prefix, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListActiveByNotebookAsync(Guid notebookId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListActiveSiblingsAsync(Guid notebookId, Guid? parentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListByTrashedRootAsync(Guid notebookId, Guid trashedRootId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListTrashRootsAsync(Guid notebookId, int skip, int take, CancellationToken cancellationToken);

    Task<int> CountTrashRootsAsync(Guid notebookId, CancellationToken cancellationToken);

    void Add(Page page);

    void RemoveRange(IEnumerable<Page> pages);
}
