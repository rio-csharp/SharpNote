using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class PageReadStore(SharpNoteDbContext dbContext) : IPageReadStore
{
    public Task<Page?> FindByIdAsync(Guid pageId, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().FirstOrDefaultAsync(page => page.Id == pageId, cancellationToken);

    public Task<Page?> FindBySlugAsync(Guid notebookId, string slug, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().FirstOrDefaultAsync(page => page.NotebookId == notebookId && page.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<PageTreeItem>> ListTreeItemsAsync(Guid notebookId, CancellationToken cancellationToken) =>
        await dbContext
            .Pages.AsNoTracking()
            .Where(page => page.NotebookId == notebookId && page.TrashedAtUtc == null)
            .OrderBy(page => page.SortKey)
            .ThenBy(page => page.Id)
            .Select(page => new PageTreeItem(page.Id, page.ParentId, page.Title, page.Icon, page.Slug))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TrashedPageResponse>> ListTrashRootsAsync(
        Guid notebookId,
        int skip,
        int take,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Pages.AsNoTracking()
            .Where(page => page.NotebookId == notebookId && page.TrashedAtUtc != null && page.TrashedRootId == page.Id)
            .OrderByDescending(page => page.TrashedAtUtc)
            .ThenByDescending(page => page.Id)
            .Skip(skip)
            .Take(take)
            .Select(page => new TrashedPageResponse(
                page.Id,
                page.NotebookId,
                page.Title,
                page.Icon,
                page.Slug,
                dbContext.Pages.Count(member => member.NotebookId == notebookId && member.TrashedRootId == page.Id && member.Id != page.Id),
                page.TrashedAtUtc!.Value
            ))
            .ToListAsync(cancellationToken);

    public Task<int> CountTrashRootsAsync(Guid notebookId, CancellationToken cancellationToken) =>
        dbContext.Pages.CountAsync(
            page => page.NotebookId == notebookId && page.TrashedAtUtc != null && page.TrashedRootId == page.Id,
            cancellationToken
        );
}
