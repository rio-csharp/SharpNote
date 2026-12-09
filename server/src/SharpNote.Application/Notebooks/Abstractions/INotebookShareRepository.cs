using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public interface INotebookShareRepository
{
    Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken);

    Task<NotebookShare?> FindByIdentifierAsync(Guid notebookId, string recipientIdentifier, CancellationToken cancellationToken);

    Task<NotebookShare?> FindByIdAsync(Guid notebookId, Guid shareId, CancellationToken cancellationToken);

    void Add(NotebookShare share);

    void Remove(NotebookShare share);

    Task DeleteAllForNotebookAsync(Guid notebookId, CancellationToken cancellationToken);
}
