using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

/// <remarks>
/// <see cref="AddAccessCode"/> only stages its change: the caller must commit the unit of work.
/// <see cref="DeleteAccessCodeAsync"/> applies its change immediately.
/// </remarks>
public interface INotebookAccessRepository
{
    Task<NotebookAccessCode?> FindAccessCodeAsync(Guid notebookId, CancellationToken cancellationToken);

    void AddAccessCode(NotebookAccessCode accessCode);

    Task<int> DeleteAccessCodeAsync(Guid notebookId, CancellationToken cancellationToken);
}
