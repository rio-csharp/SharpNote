using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookRepository(SharpNoteDbContext dbContext) : INotebookRepository
{
    public async Task<NotebookAccess?> FindAccessibleAsync(Guid userId, Guid notebookId, CancellationToken cancellationToken, bool lockForUpdate = false)
    {
        // Lock before checking shares so a grant cannot race with trashing the same notebook.
        if (lockForUpdate && !await ForUpdate(notebookId).AnyAsync(cancellationToken))
        {
            return null;
        }

        // The owner row carries no share, so the role is decided here rather than by a union over shares.
        var accessible = await (from notebook in dbContext.Notebooks
                                join owner in dbContext.Users on notebook.OwnerId equals owner.Id
                                where notebook.Id == notebookId
                                join share in dbContext.NotebookShares.Where(candidate => candidate.RecipientId != null)
                                    on new { NotebookId = notebook.Id, RecipientId = (Guid?)userId }
                                    equals new { share.NotebookId, share.RecipientId }
                                    into shares
                                from share in shares.DefaultIfEmpty()
                                where notebook.OwnerId == userId || share != null
                                select new
                                {
                                    Notebook = notebook,
                                    OwnerUserName = owner.UserName,
                                    OwnerDisplayName = owner.DisplayName,
                                    ShareRole = share == null ? (NotebookRole?)null : share.Role,
                                })
            .FirstOrDefaultAsync(cancellationToken);

        if (accessible is null)
        {
            return null;
        }

        return new NotebookAccess(
            accessible.Notebook,
            accessible.OwnerUserName,
            accessible.OwnerDisplayName,
            accessible.Notebook.OwnerId == userId ? NotebookRole.Manage : accessible.ShareRole!.Value);
    }

    public Task<Notebook?> FindForUpdateAsync(Guid notebookId, CancellationToken cancellationToken)
        => ForUpdate(notebookId).SingleOrDefaultAsync(cancellationToken);

    public Task<Notebook?> FindBySlugAsync(Guid ownerId, string slug, CancellationToken cancellationToken)
        => dbContext.Notebooks
            .AsNoTracking()
            .FirstOrDefaultAsync(
                notebook => notebook.OwnerId == ownerId && notebook.Slug == slug,
                cancellationToken);

    public Task<bool> SlugExistsAsync(Guid ownerId, string slug, CancellationToken cancellationToken)
        => dbContext.Notebooks.AnyAsync(notebook => notebook.OwnerId == ownerId && notebook.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListOwnedAsync(Guid ownerId, NotebookListScope scope, string? search, NotebookSort? sort, int skip, int take, CancellationToken cancellationToken)
        => await Summaries(Owned(ownerId, scope, search), sort, scope)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> CountOwnedAsync(Guid ownerId, NotebookListScope scope, string? search, CancellationToken cancellationToken)
        => Owned(ownerId, scope, search).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListPublicAsync(string? search, NotebookSort? sort, int skip, int take, CancellationToken cancellationToken)
        => await Summaries(Public(search), sort)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> CountPublicAsync(string? search, CancellationToken cancellationToken)
        => Public(search).CountAsync(cancellationToken);

    private IQueryable<Notebook> ForUpdate(Guid notebookId)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Locking a notebook for update requires a transaction.");
        }

        return dbContext.Notebooks.FromSql($"SELECT * FROM [Notebooks] WITH (UPDLOCK) WHERE [Id] = {notebookId}");
    }

    private IQueryable<Notebook> Owned(Guid ownerId, NotebookListScope scope, string? search)
    {
        var owned = dbContext.Notebooks.Where(notebook => notebook.OwnerId == ownerId);

        owned = scope == NotebookListScope.Trash
            ? owned.Where(notebook => notebook.TrashedAtUtc != null)
            : owned.Where(notebook => notebook.TrashedAtUtc == null);

        return owned.WhereMatchesSearch(search);
    }

    private IQueryable<Notebook> Public(string? search)
        => dbContext.Notebooks
            .Where(notebook => notebook.TrashedAtUtc == null && notebook.Visibility == NotebookVisibility.Public)
            .WhereMatchesSearch(search);

    public void Add(Notebook notebook) => dbContext.Notebooks.Add(notebook);

    public void Remove(Notebook notebook) => dbContext.Notebooks.Remove(notebook);

    private IQueryable<NotebookSummaryData> Summaries(IQueryable<Notebook> notebooks, NotebookSort? sort, NotebookListScope? scope = null)
    {
        var joined = from notebook in notebooks
                     join owner in dbContext.Users on notebook.OwnerId equals owner.Id
                     select new { notebook, owner };

        var ordered = sort switch
        {
            NotebookSort.CreatedDesc => joined.OrderByDescending(x => x.notebook.CreatedAtUtc).ThenByDescending(x => x.notebook.Id),
            NotebookSort.TitleAsc => joined.OrderBy(x => x.notebook.Title).ThenBy(x => x.notebook.Id),
            NotebookSort.UpdatedDesc => joined.OrderByDescending(x => x.notebook.UpdatedAtUtc).ThenByDescending(x => x.notebook.Id),
            _ when scope == NotebookListScope.Trash => joined.OrderByDescending(x => x.notebook.TrashedAtUtc).ThenByDescending(x => x.notebook.Id),
            _ => joined.OrderByDescending(x => x.notebook.UpdatedAtUtc).ThenByDescending(x => x.notebook.Id),
        };

        return ordered.Select(x => new NotebookSummaryData(
            x.notebook.Id,
            x.owner.UserName,
            x.owner.DisplayName,
            x.notebook.Slug,
            x.notebook.Title,
            x.notebook.Visibility,
            x.notebook.UpdatedAtUtc,
            x.notebook.Description));
    }
}
