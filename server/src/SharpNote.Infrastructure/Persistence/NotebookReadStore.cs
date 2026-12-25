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

        if (scope == NotebookListScope.Trash)
        {
            var trashedPage = owned
                .OrderByDescending(notebook => notebook.TrashedAtUtc)
                .ThenByDescending(notebook => notebook.Id)
                .Skip(skip)
                .Take(take);

            return await (
                from item in trashedPage.WithLastActivity(dbContext)
                join owner in dbContext.Users on item.Notebook.OwnerId equals owner.Id
                orderby item.Notebook.TrashedAtUtc descending, item.Notebook.Id descending
                select new NotebookSummaryData(
                    item.Notebook.Id,
                    owner.UserName,
                    owner.DisplayName,
                    item.Notebook.Slug,
                    item.Notebook.Title,
                    item.Notebook.Description,
                    item.Notebook.Icon,
                    item.Notebook.Visibility,
                    item.LastActivityAtUtc,
                    null,
                    item.Notebook.TrashedAtUtc
                )
            ).ToListAsync(cancellationToken);
        }

        return await (
            from item in owned.WithLastActivity(dbContext)
            join owner in dbContext.Users on item.Notebook.OwnerId equals owner.Id
            orderby item.Notebook.IsPinned descending, item.LastActivityAtUtc descending, item.Notebook.Id descending
            select new NotebookSummaryData(
                item.Notebook.Id,
                owner.UserName,
                owner.DisplayName,
                item.Notebook.Slug,
                item.Notebook.Title,
                item.Notebook.Description,
                item.Notebook.Icon,
                item.Notebook.Visibility,
                item.LastActivityAtUtc,
                item.Notebook.IsPinned,
                null
            )
        )
            .Skip(skip)
            .Take(take)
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
            from item in Public(search).WithLastActivity(dbContext)
            join owner in dbContext.Users on item.Notebook.OwnerId equals owner.Id
            orderby item.LastActivityAtUtc descending, item.Notebook.Id descending
            select new NotebookSummaryData(
                item.Notebook.Id,
                owner.UserName,
                owner.DisplayName,
                item.Notebook.Slug,
                item.Notebook.Title,
                item.Notebook.Description,
                item.Notebook.Icon,
                item.Notebook.Visibility,
                item.LastActivityAtUtc,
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
