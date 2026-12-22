using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public interface INotebookShareRepository
{
    Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken);

    void Add(NotebookShare share);

    void Remove(NotebookShare share);

    Task DeleteAllForNotebookAsync(Guid notebookId, CancellationToken cancellationToken);
}
