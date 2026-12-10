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
            join share in dbContext.NotebookShares.Where(candidate => candidate.RecipientId != null)
                on new { NotebookId = notebook.Id, RecipientId = (Guid?)userId } equals new { share.NotebookId, share.RecipientId }
                into shares
            from share in shares.DefaultIfEmpty()
            where notebook.OwnerId == userId || share != null
            select new
            {
                Notebook = notebook,
                OwnerUserName = owner.UserName,
                OwnerDisplayName = owner.DisplayName,
                ShareRole = share == null ? (NotebookRole?)null : share.Role,
            }
        ).FirstOrDefaultAsync(cancellationToken);

        if (accessible is null)
        {
            return null;
        }

        return new NotebookAccess(
            accessible.Notebook,
            accessible.OwnerUserName,
            accessible.OwnerDisplayName,
            accessible.Notebook.OwnerId == userId ? NotebookRole.Manage : accessible.ShareRole!.Value
        );
    }

    public Task<Notebook?> FindForUpdateAsync(Guid notebookId, CancellationToken cancellationToken) =>
        ForUpdate(notebookId).SingleOrDefaultAsync(cancellationToken);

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
