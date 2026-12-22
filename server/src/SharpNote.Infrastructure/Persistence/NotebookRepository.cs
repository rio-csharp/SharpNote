using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookRepository(SharpNoteDbContext dbContext) : INotebookRepository
{
    public async Task<NotebookAccess?> FindAccessibleAsync(
        Guid userId,
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    )
    {
        if (lockForUpdate && !await ForUpdate(notebookId).AnyAsync(cancellationToken))
        {
            return null;
        }

        var accessible = await (
            from notebook in dbContext.Notebooks
            join owner in dbContext.Users on notebook.OwnerId equals owner.Id
            where notebook.Id == notebookId
            join share in dbContext.NotebookShares
                on new { NotebookId = notebook.Id, RecipientId = userId } equals new { share.NotebookId, share.RecipientId }
                into shares
            from share in shares.DefaultIfEmpty()
            where notebook.OwnerId == userId || share != null
            select new
            {
                Notebook = notebook,
                OwnerUserName = owner.UserName,
                OwnerDisplayName = owner.DisplayName,
                IsSharedRecipient = share != null,
            }
        ).FirstOrDefaultAsync(cancellationToken);

        return accessible is null
            ? null
            : new NotebookAccess(accessible.Notebook, accessible.OwnerUserName, accessible.OwnerDisplayName, accessible.IsSharedRecipient);
    }

    public Task<Notebook?> FindForUpdateAsync(Guid notebookId, CancellationToken cancellationToken) =>
        ForUpdate(notebookId).SingleOrDefaultAsync(cancellationToken);

    public Task<Notebook?> FindBySlugAsync(Guid ownerId, string slug, CancellationToken cancellationToken) =>
        dbContext
            .Notebooks.AsNoTracking()
            .FirstOrDefaultAsync(notebook => notebook.OwnerId == ownerId && notebook.Slug == slug, cancellationToken);

    public Task<Notebook?> FindByTitleAsync(Guid ownerId, string title, CancellationToken cancellationToken)
    {
        var normalized = title.Trim().ToLowerInvariant();
        return dbContext
            .Notebooks.AsNoTracking()
            .FirstOrDefaultAsync(notebook => notebook.OwnerId == ownerId && notebook.Title.ToLower() == normalized, cancellationToken);
    }

    public Task<bool> SlugExistsAsync(Guid ownerId, string slug, CancellationToken cancellationToken) =>
        dbContext.Notebooks.AnyAsync(notebook => notebook.OwnerId == ownerId && notebook.Slug == slug, cancellationToken);

    public void Add(Notebook notebook) => dbContext.Notebooks.Add(notebook);

    public void Remove(Notebook notebook) => dbContext.Notebooks.Remove(notebook);

    private IQueryable<Notebook> ForUpdate(Guid notebookId)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Locking a notebook for update requires a transaction.");
        }

        return dbContext.Notebooks.FromSql($"SELECT *, xmin FROM \"Notebooks\" WHERE \"Id\" = {notebookId} FOR NO KEY UPDATE");
    }
}
