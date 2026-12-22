using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookReadStore(SharpNoteDbContext dbContext) : INotebookReadStore
{
    public Task<Notebook?> FindByIdAsync(Guid notebookId, CancellationToken cancellationToken) =>
        dbContext.Notebooks.AsNoTracking().FirstOrDefaultAsync(notebook => notebook.Id == notebookId, cancellationToken);

    public Task<Notebook?> FindBySlugAsync(Guid ownerId, string slug, CancellationToken cancellationToken) =>
        dbContext
            .Notebooks.AsNoTracking()
            .FirstOrDefaultAsync(notebook => notebook.OwnerId == ownerId && notebook.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListOwnedAsync(
        Guid ownerId,
        NotebookListScope scope,
        string? search,
        int skip,
        int take,
        CancellationToken cancellationToken
    )
    {
        var owned = Owned(ownerId, scope, search);

        var projected =
            from notebook in owned
            join owner in dbContext.Users on notebook.OwnerId equals owner.Id
            let latestPageAtUtc = dbContext
                .Pages.Where(page => page.NotebookId == notebook.Id && page.TrashedAtUtc == null)
                .Max(page => (DateTimeOffset?)page.UpdatedAtUtc)
            let lastActivityAtUtc = latestPageAtUtc != null && latestPageAtUtc.Value > notebook.UpdatedAtUtc
                ? latestPageAtUtc.Value
                : notebook.UpdatedAtUtc
            select new
            {
                notebook.Id,
                owner.UserName,
                owner.DisplayName,
                notebook.Slug,
                notebook.Title,
                notebook.Description,
                notebook.Icon,
                notebook.Visibility,
                notebook.IsPinned,
                notebook.TrashedAtUtc,
                LastActivityAtUtc = lastActivityAtUtc,
            };

        if (scope == NotebookListScope.Trash)
        {
            return await projected
                .OrderByDescending(x => x.TrashedAtUtc)
                .ThenByDescending(x => x.Id)
                .Skip(skip)
                .Take(take)
                .Select(x => new NotebookSummaryData(
                    x.Id,
                    x.UserName,
                    x.DisplayName,
                    x.Slug,
                    x.Title,
                    x.Description,
                    x.Icon,
                    x.Visibility,
                    x.LastActivityAtUtc,
                    null,
                    x.TrashedAtUtc
                ))
                .ToListAsync(cancellationToken);
        }

        return await projected
            .OrderByDescending(x => x.IsPinned)
            .ThenByDescending(x => x.LastActivityAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new NotebookSummaryData(
                x.Id,
                x.UserName,
                x.DisplayName,
                x.Slug,
                x.Title,
                x.Description,
                x.Icon,
                x.Visibility,
                x.LastActivityAtUtc,
                x.IsPinned,
                null
            ))
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountOwnedAsync(Guid ownerId, NotebookListScope scope, string? search, CancellationToken cancellationToken) =>
        Owned(ownerId, scope, search).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListPublicAsync(
        string? search,
        int skip,
        int take,
        CancellationToken cancellationToken
    ) =>
        await (
            from notebook in Public(search)
            join owner in dbContext.Users on notebook.OwnerId equals owner.Id
            let latestPageAtUtc = dbContext
                .Pages.Where(page => page.NotebookId == notebook.Id && page.TrashedAtUtc == null)
                .Max(page => (DateTimeOffset?)page.UpdatedAtUtc)
            let lastActivityAtUtc = latestPageAtUtc != null && latestPageAtUtc.Value > notebook.UpdatedAtUtc
                ? latestPageAtUtc.Value
                : notebook.UpdatedAtUtc
            orderby lastActivityAtUtc descending, notebook.Id descending
            select new NotebookSummaryData(
                notebook.Id,
                owner.UserName,
                owner.DisplayName,
                notebook.Slug,
                notebook.Title,
                notebook.Description,
                notebook.Icon,
                notebook.Visibility,
                lastActivityAtUtc,
                null,
                null
            )
        )
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> CountPublicAsync(string? search, CancellationToken cancellationToken) => Public(search).CountAsync(cancellationToken);

    private IQueryable<Notebook> Owned(Guid ownerId, NotebookListScope scope, string? search)
    {
        var owned = dbContext.Notebooks.Where(notebook => notebook.OwnerId == ownerId);

        owned =
            scope == NotebookListScope.Trash
                ? owned.Where(notebook => notebook.TrashedAtUtc != null)
                : owned.Where(notebook => notebook.TrashedAtUtc == null);

        return owned.WhereMatchesSearch(search);
    }

    private IQueryable<Notebook> Public(string? search) =>
        dbContext
            .Notebooks.Where(notebook => notebook.TrashedAtUtc == null && notebook.Visibility == NotebookVisibility.Public)
            .WhereMatchesSearch(search);
}
