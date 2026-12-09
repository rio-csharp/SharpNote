using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class PageReadStore(SharpNoteDbContext dbContext) : IPageReadStore
{
    public Task<Page?> FindByIdAsync(Guid pageId, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().FirstOrDefaultAsync(page => page.Id == pageId, cancellationToken);

    public Task<Page?> FindBySlugAsync(Guid notebookId, string slug, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().FirstOrDefaultAsync(page => page.NotebookId == notebookId && page.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<Page>> ListActiveByNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        await dbContext
            .Pages.AsNoTracking()
            .Where(page => page.NotebookId == notebookId && page.TrashedAtUtc == null)
            .OrderBy(page => page.SortKey)
            .ThenBy(page => page.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Page>> ListTrashRootsAsync(Guid notebookId, int skip, int take, CancellationToken cancellationToken) =>
        await dbContext
            .Pages.AsNoTracking()
            .Where(page => page.NotebookId == notebookId && page.TrashedAtUtc != null && page.TrashedRootId == page.Id)
            .OrderByDescending(page => page.TrashedAtUtc)
            .ThenByDescending(page => page.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> CountTrashRootsAsync(Guid notebookId, CancellationToken cancellationToken) =>
        dbContext.Pages.CountAsync(
            page => page.NotebookId == notebookId && page.TrashedAtUtc != null && page.TrashedRootId == page.Id,
            cancellationToken
        );
}
