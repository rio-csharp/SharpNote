using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakePageRepository : IPageRepository, IPageReadStore
{
    private readonly List<Page> _pendingAdd = [];
    private readonly List<Page> _pendingRemove = [];

    public List<Page> Pages { get; } = [];

    public void Seed(params Page[] pages) => Pages.AddRange(pages);

    public void Commit()
    {
        Pages.AddRange(_pendingAdd);
        _pendingAdd.Clear();

        foreach (var page in _pendingRemove)
        {
            Pages.Remove(page);
        }

        _pendingRemove.Clear();
    }

    public Task<Guid?> FindNotebookIdAsync(Guid pageId, CancellationToken cancellationToken) =>
        Task.FromResult(Pages.FirstOrDefault(page => page.Id == pageId)?.NotebookId);

    public Task<Page?> FindByIdAsync(Guid pageId, CancellationToken cancellationToken) =>
        Task.FromResult(Pages.FirstOrDefault(page => page.Id == pageId));

    public Task<Page?> FindTrackedByIdAsync(Guid pageId, CancellationToken cancellationToken) => FindByIdAsync(pageId, cancellationToken);

    public Task<Page?> FindBySlugAsync(Guid notebookId, string slug, CancellationToken cancellationToken) =>
        Task.FromResult(Pages.FirstOrDefault(page => page.NotebookId == notebookId && page.Slug == slug));

    public Task<bool> SlugExistsAsync(Guid notebookId, string slug, CancellationToken cancellationToken) =>
        Task.FromResult(Pages.Any(page => page.NotebookId == notebookId && page.Slug == slug));

    public Task<IReadOnlyList<string>> ListSlugsStartingWithAsync(Guid notebookId, string prefix, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(
            Pages
                .Where(page => page.NotebookId == notebookId && page.Slug.StartsWith(prefix, StringComparison.Ordinal))
                .Select(page => page.Slug)
                .ToList()
        );

    public Task<IReadOnlyList<Page>> ListActiveByNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Page>>(
            Pages
                .Where(page => page.NotebookId == notebookId && !page.IsTrashed)
                .OrderBy(page => page.SortKey, StringComparer.Ordinal)
                .ThenBy(page => page.Id)
                .ToList()
        );

    public Task<IReadOnlyList<Page>> ListActiveSiblingsAsync(Guid notebookId, Guid? parentId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Page>>(
            Pages
                .Where(page => page.NotebookId == notebookId && page.ParentId == parentId && !page.IsTrashed)
                .OrderBy(page => page.SortKey, StringComparer.Ordinal)
                .ThenBy(page => page.Id)
                .ToList()
        );

    public Task<IReadOnlyList<Page>> ListByTrashedRootAsync(Guid notebookId, Guid trashedRootId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Page>>(
            Pages.Where(page => page.NotebookId == notebookId && page.TrashedRootId == trashedRootId).ToList()
        );

    public Task<IReadOnlyList<Page>> ListTrashRootsAsync(Guid notebookId, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Page>>(
            Pages
                .Where(page => page.NotebookId == notebookId && page.IsTrashRoot)
                .OrderByDescending(page => page.TrashedAtUtc)
                .ThenByDescending(page => page.Id)
                .Skip(skip)
                .Take(take)
                .ToList()
        );

    public Task<int> CountTrashRootsAsync(Guid notebookId, CancellationToken cancellationToken) =>
        Task.FromResult(Pages.Count(page => page.NotebookId == notebookId && page.IsTrashRoot));

    public void Add(Page page) => _pendingAdd.Add(page);

    public void RemoveRange(IEnumerable<Page> pages) => _pendingRemove.AddRange(pages);
}
