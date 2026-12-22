using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public interface INotebookRepository
{
    /// <remarks>
    /// With <paramref name="lockForUpdate"/> enabled, the notebook is locked before access is checked.
    /// The caller must start a transaction first; the lock is held until that transaction ends.
    /// </remarks>
    Task<NotebookAccess?> FindAccessibleAsync(
        Guid userId,
        Guid notebookId,
        CancellationToken cancellationToken,
        bool lockForUpdate = false
    );

    /// <summary>Locks the notebook without checking access. The caller must start a transaction first.</summary>
    Task<Notebook?> FindForUpdateAsync(Guid notebookId, CancellationToken cancellationToken);

    Task<Notebook?> FindBySlugAsync(Guid ownerId, string slug, CancellationToken cancellationToken);

    Task<Notebook?> FindByTitleAsync(Guid ownerId, string title, CancellationToken cancellationToken);

    Task<bool> SlugExistsAsync(Guid ownerId, string slug, CancellationToken cancellationToken);

    void Add(Notebook notebook);

    void Remove(Notebook notebook);
}

public sealed record NotebookAccess(Notebook Notebook, string OwnerUserName, string OwnerDisplayName, bool IsSharedRecipient);
