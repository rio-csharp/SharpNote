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
        NotebookSort? sort,
        int skip,
        int take,
        CancellationToken cancellationToken
    ) => await Summaries(Owned(ownerId, scope, search), sort, scope).Skip(skip).Take(take).ToListAsync(cancellationToken);

    public Task<int> CountOwnedAsync(Guid ownerId, NotebookListScope scope, string? search, CancellationToken cancellationToken) =>
        Owned(ownerId, scope, search).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListPublicAsync(
        string? search,
        NotebookSort? sort,
        int skip,
        int take,
        CancellationToken cancellationToken
    ) => await Summaries(Public(search), sort).Skip(skip).Take(take).ToListAsync(cancellationToken);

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

    private IQueryable<NotebookSummaryData> Summaries(IQueryable<Notebook> notebooks, NotebookSort? sort, NotebookListScope? scope = null)
    {
        var joined =
            from notebook in notebooks
            join owner in dbContext.Users on notebook.OwnerId equals owner.Id
            select new { notebook, owner };

        var ordered = joined.OrderByNotebookSort(
            sort,
            x => x.notebook,
            q =>
                scope == NotebookListScope.Trash
                    ? q.OrderByDescending(x => x.notebook.TrashedAtUtc).ThenByDescending(x => x.notebook.Id)
                    : q.OrderByDescending(x => x.notebook.UpdatedAtUtc).ThenByDescending(x => x.notebook.Id)
        );

        return ordered.Select(x => new NotebookSummaryData(
            x.notebook.Id,
            x.owner.UserName,
            x.owner.DisplayName,
            x.notebook.Slug,
            x.notebook.Title,
            x.notebook.Visibility,
            x.notebook.UpdatedAtUtc,
            x.notebook.Description
        ));
    }
}
