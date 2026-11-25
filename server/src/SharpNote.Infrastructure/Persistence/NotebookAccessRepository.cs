using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class NotebookAccessRepository(SharpNoteDbContext dbContext) : INotebookAccessRepository
{
    public Task<NotebookAccessCode?> FindAccessCodeAsync(Guid notebookId, CancellationToken cancellationToken)
        => dbContext.NotebookAccessCodes.FirstOrDefaultAsync(
            accessCode => accessCode.NotebookId == notebookId,
            cancellationToken);

    public void AddAccessCode(NotebookAccessCode accessCode) => dbContext.NotebookAccessCodes.Add(accessCode);

    public Task<int> DeleteAccessCodeAsync(Guid notebookId, CancellationToken cancellationToken)
        => dbContext.NotebookAccessCodes
            .Where(accessCode => accessCode.NotebookId == notebookId)
            .ExecuteDeleteAsync(cancellationToken);
}
