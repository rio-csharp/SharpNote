using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class PageRepository(SharpNoteDbContext dbContext) : IPageRepository
{
    public Task<Guid?> FindNotebookIdAsync(Guid pageId, CancellationToken cancellationToken) =>
        dbContext
            .Pages.AsNoTracking()
            .Where(page => page.Id == pageId)
            .Select(page => (Guid?)page.NotebookId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Page?> FindTrackedByIdAsync(Guid pageId, CancellationToken cancellationToken) =>
        dbContext.Pages.FirstOrDefaultAsync(page => page.Id == pageId, cancellationToken);

    public Task<bool> SlugExistsAsync(Guid notebookId, string slug, CancellationToken cancellationToken) =>
        dbContext.Pages.AnyAsync(page => page.NotebookId == notebookId && page.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<string>> ListSlugsStartingWithAsync(
        Guid notebookId,
        string prefix,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Pages.AsNoTracking()
            .Where(page => page.NotebookId == notebookId && page.Slug.StartsWith(prefix))
            .Select(page => page.Slug)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Page>> ListActiveByNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        await dbContext
            .Pages.Where(page => page.NotebookId == notebookId && page.TrashedAtUtc == null)
            .OrderBy(page => page.SortKey)
            .ThenBy(page => page.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Page>> ListActiveSiblingsAsync(Guid notebookId, Guid? parentId, CancellationToken cancellationToken) =>
        await dbContext
            .Pages.Where(page => page.NotebookId == notebookId && page.ParentId == parentId && page.TrashedAtUtc == null)
            .OrderBy(page => page.SortKey)
            .ThenBy(page => page.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Page>> ListByTrashedRootAsync(
        Guid notebookId,
        Guid trashedRootId,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Pages.Where(page => page.NotebookId == notebookId && page.TrashedRootId == trashedRootId)
            .ToListAsync(cancellationToken);

    public void Add(Page page) => dbContext.Pages.Add(page);

    public void RemoveRange(IEnumerable<Page> pages) => dbContext.Pages.RemoveRange(pages);
}
