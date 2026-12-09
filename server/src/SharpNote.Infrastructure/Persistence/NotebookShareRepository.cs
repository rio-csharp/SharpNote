using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookShareRepository(SharpNoteDbContext dbContext) : INotebookShareRepository
{
    public Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.FirstOrDefaultAsync(
            share => share.NotebookId == notebookId && share.RecipientId != null && share.RecipientId == recipientId,
            cancellationToken
        );

    public Task<NotebookShare?> FindByIdentifierAsync(Guid notebookId, string recipientIdentifier, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.FirstOrDefaultAsync(
            share => share.NotebookId == notebookId && share.RecipientIdentifier == recipientIdentifier,
            cancellationToken
        );

    public Task<NotebookShare?> FindByIdAsync(Guid notebookId, Guid shareId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.FirstOrDefaultAsync(share => share.Id == shareId && share.NotebookId == notebookId, cancellationToken);

    public void Add(NotebookShare share) => dbContext.NotebookShares.Add(share);

    public void Remove(NotebookShare share) => dbContext.NotebookShares.Remove(share);

    public Task DeleteAllForNotebookAsync(Guid notebookId, CancellationToken cancellationToken) =>
        dbContext.NotebookShares.Where(share => share.NotebookId == notebookId).ExecuteDeleteAsync(cancellationToken);
}
