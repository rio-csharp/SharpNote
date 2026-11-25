using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookRepository(SharpNoteDbContext dbContext) : INotebookRepository
{
    public async Task<NotebookAccess?> FindAccessibleAsync(Guid userId, Guid notebookId, CancellationToken cancellationToken)
    {
        // The owner row carries no share, so the role is decided here rather than by a union over shares.
        var accessible = await (from notebook in dbContext.Notebooks
                                join owner in dbContext.Users on notebook.OwnerId equals owner.Id
                                where notebook.Id == notebookId
                                join share in dbContext.NotebookShares
                                    on new { NotebookId = notebook.Id, RecipientId = userId }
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

    public Task<Notebook?> FindBySlugAsync(Guid ownerId, string slug, CancellationToken cancellationToken)
        => dbContext.Notebooks
            .AsNoTracking()
            .FirstOrDefaultAsync(
                notebook => notebook.OwnerId == ownerId && notebook.Slug == slug,
                cancellationToken);

    public Task<bool> SlugExistsAsync(Guid ownerId, string slug, CancellationToken cancellationToken)
        => dbContext.Notebooks.AnyAsync(notebook => notebook.OwnerId == ownerId && notebook.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<NotebookSummaryData>> ListOwnedAsync(Guid ownerId, NotebookListScope scope, int skip, int take, CancellationToken cancellationToken)
    {
        var summaries = scope == NotebookListScope.Trash
            ? Summaries(dbContext.Notebooks
                .Where(notebook => notebook.OwnerId == ownerId && notebook.TrashedAtUtc != null)
                .OrderByDescending(notebook => notebook.TrashedAtUtc)
                .ThenByDescending(notebook => notebook.Id))
            : Summaries(dbContext.Notebooks
                .Where(notebook => notebook.OwnerId == ownerId && notebook.TrashedAtUtc == null)
                .OrderByDescending(notebook => notebook.UpdatedAtUtc)
                .ThenByDescending(notebook => notebook.Id));

        return await summaries.Skip(skip).Take(take).ToListAsync(cancellationToken);
    }

    public Task<int> CountOwnedAsync(Guid ownerId, NotebookListScope scope, CancellationToken cancellationToken)
    {
        var owned = dbContext.Notebooks.Where(notebook => notebook.OwnerId == ownerId);

        return scope == NotebookListScope.Trash
            ? owned.CountAsync(notebook => notebook.TrashedAtUtc != null, cancellationToken)
            : owned.CountAsync(notebook => notebook.TrashedAtUtc == null, cancellationToken);
    }

    public async Task<IReadOnlyList<NotebookSummaryData>> ListPublicAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var summaries = Summaries(dbContext.Notebooks
            .Where(notebook => notebook.TrashedAtUtc == null && notebook.Visibility == NotebookVisibility.Public)
            .OrderByDescending(notebook => notebook.UpdatedAtUtc)
            .ThenByDescending(notebook => notebook.Id));

        return await summaries.Skip(skip).Take(take).ToListAsync(cancellationToken);
    }

    public Task<int> CountPublicAsync(CancellationToken cancellationToken)
        => dbContext.Notebooks.CountAsync(
            notebook => notebook.TrashedAtUtc == null && notebook.Visibility == NotebookVisibility.Public,
            cancellationToken);

    public void Add(Notebook notebook) => dbContext.Notebooks.Add(notebook);

    public void Remove(Notebook notebook) => dbContext.Notebooks.Remove(notebook);

    private IQueryable<NotebookSummaryData> Summaries(IQueryable<Notebook> notebooks)
        => from notebook in notebooks
           join owner in dbContext.Users on notebook.OwnerId equals owner.Id
           select new NotebookSummaryData(
               notebook.Id,
               owner.UserName,
               owner.DisplayName,
               notebook.Slug,
               notebook.Title,
               notebook.Visibility,
               notebook.UpdatedAtUtc);
}
