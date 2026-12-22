using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Abstractions;

public interface IPageRepository
{
    Task<Guid?> FindNotebookIdAsync(Guid pageId, CancellationToken cancellationToken);

    Task<Page?> FindTrackedByIdAsync(Guid pageId, CancellationToken cancellationToken);

    Task<bool> SlugExistsAsync(Guid notebookId, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetAncestorChainAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken);

    Task<int> GetSubtreeHeightAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListActiveSubtreeAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListActiveSiblingsAsync(Guid notebookId, Guid? parentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> ListByTrashedRootAsync(Guid notebookId, Guid trashedRootId, CancellationToken cancellationToken);

    void Add(Page page);

    void RemoveRange(IEnumerable<Page> pages);
}
