using SharpNote.Application.Pages;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakePageRepository : IPageRepository, IPageReadStore
{
    private readonly List<Page> _pendingAdd = [];
    private readonly List<Page> _pendingRemove = [];

    public List<Page> Pages { get; } = [];

    public int AncestorChainCalls { get; private set; }

    public int SubtreeHeightCalls { get; private set; }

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

    public Task<IReadOnlyList<Guid>> GetAncestorChainAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken)
    {
        AncestorChainCalls++;
        var anchor = Pages.FirstOrDefault(page => page.Id == pageId && page.NotebookId == notebookId && !page.IsTrashed);
        if (anchor is null)
        {
            return Task.FromResult<IReadOnlyList<Guid>>([]);
        }

        var chain = new List<Guid>();
        var visited = new HashSet<Guid>();
        var current = anchor;

        while (true)
        {
            if (chain.Count >= Page.MaxDepth || !visited.Add(current.Id))
            {
                throw new InvalidOperationException("Page hierarchy is corrupt.");
            }

            chain.Add(current.Id);
            if (current.ParentId is not { } parentId)
            {
                return Task.FromResult<IReadOnlyList<Guid>>(chain);
            }

            var parent = Pages.FirstOrDefault(page => page.Id == parentId && page.NotebookId == notebookId && !page.IsTrashed);
            if (parent is null)
            {
                throw new InvalidOperationException("Page hierarchy is corrupt.");
            }

            current = parent;
        }
    }

    public Task<int> GetSubtreeHeightAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken)
    {
        SubtreeHeightCalls++;
        var anchor = Pages.FirstOrDefault(page => page.Id == pageId && page.NotebookId == notebookId && !page.IsTrashed);
        if (anchor is null)
        {
            return Task.FromResult(0);
        }

        var maxDepth = 1;
        var queue = new Queue<(Guid Id, int Depth)>();
        var visited = new HashSet<Guid> { anchor.Id };
        queue.Enqueue((anchor.Id, 1));

        while (queue.Count > 0)
        {
            var (id, depth) = queue.Dequeue();
            if (depth > Page.MaxDepth)
            {
                throw new InvalidOperationException("Page hierarchy is corrupt.");
            }

            maxDepth = Math.Max(maxDepth, depth);
            foreach (var child in Pages.Where(page => page.NotebookId == notebookId && !page.IsTrashed && page.ParentId == id))
            {
                if (!visited.Add(child.Id) || depth + 1 > Page.MaxDepth)
                {
                    throw new InvalidOperationException("Page hierarchy is corrupt.");
                }

                queue.Enqueue((child.Id, depth + 1));
            }
        }

        return Task.FromResult(maxDepth);
    }

    public Task<IReadOnlyList<Page>> ListActiveSubtreeAsync(Guid notebookId, Guid pageId, CancellationToken cancellationToken)
    {
        var anchor = Pages.FirstOrDefault(page => page.Id == pageId && page.NotebookId == notebookId && !page.IsTrashed);
        if (anchor is null)
        {
            return Task.FromResult<IReadOnlyList<Page>>([]);
        }

        var result = new List<Page>();
        var queue = new Queue<(Page Page, int Depth)>();
        var visited = new HashSet<Guid> { anchor.Id };
        queue.Enqueue((anchor, 1));

        while (queue.Count > 0)
        {
            var (current, depth) = queue.Dequeue();
            if (depth > Page.MaxDepth)
            {
                throw new InvalidOperationException("Page hierarchy is corrupt.");
            }

            result.Add(current);
            foreach (var child in Pages.Where(page => page.NotebookId == notebookId && !page.IsTrashed && page.ParentId == current.Id))
            {
                if (!visited.Add(child.Id) || depth + 1 > Page.MaxDepth)
                {
                    throw new InvalidOperationException("Page hierarchy is corrupt.");
                }

                queue.Enqueue((child, depth + 1));
            }
        }

        return Task.FromResult<IReadOnlyList<Page>>(result);
    }

    public Task<IReadOnlyList<PageTreeItem>> ListTreeItemsAsync(Guid notebookId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PageTreeItem>>(
            Pages
                .Where(page => page.NotebookId == notebookId && !page.IsTrashed)
                .OrderBy(page => page.SortKey, StringComparer.Ordinal)
                .ThenBy(page => page.Id)
                .Select(page => new PageTreeItem(page.Id, page.ParentId, page.Title, page.Icon, page.Slug))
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

    public Task<IReadOnlyList<TrashedPageResponse>> ListTrashRootsAsync(
        Guid notebookId,
        int skip,
        int take,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<IReadOnlyList<TrashedPageResponse>>(
            Pages
                .Where(page => page.NotebookId == notebookId && page.IsTrashRoot)
                .OrderByDescending(page => page.TrashedAtUtc)
                .ThenByDescending(page => page.Id)
                .Skip(skip)
                .Take(take)
                .Select(root => new TrashedPageResponse(
                    root.Id,
                    root.NotebookId,
                    root.Title,
                    root.Icon,
                    root.Slug,
                    Pages.Count(member => member.NotebookId == notebookId && member.TrashedRootId == root.Id && member.Id != root.Id),
                    root.TrashedAtUtc!.Value
                ))
                .ToList()
        );

    public Task<int> CountTrashRootsAsync(Guid notebookId, CancellationToken cancellationToken) =>
        Task.FromResult(Pages.Count(page => page.NotebookId == notebookId && page.IsTrashRoot));

    public void Add(Page page) => _pendingAdd.Add(page);

    public void RemoveRange(IEnumerable<Page> pages) => _pendingRemove.AddRange(pages);
}
