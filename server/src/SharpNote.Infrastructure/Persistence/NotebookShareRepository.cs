using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookShareRepository(SharpNoteDbContext dbContext) : INotebookShareRepository
{
    public Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.FirstOrDefaultAsync(
            share => share.NotebookId == notebookId && share.RecipientId == recipientId,
            cancellationToken
        );

    public void Add(NotebookShare share) => dbContext.NotebookShares.Add(share);

    public void Remove(NotebookShare share) => dbContext.NotebookShares.Remove(share);

    public Task DeleteAllForNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.Where(share => share.NotebookId == notebookId).ExecuteDeleteAsync(cancellationToken);
}
