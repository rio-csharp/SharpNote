using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

/// <remarks>
/// <see cref="Add"/> and <see cref="Remove"/> only stage their change: the caller must commit the unit of work.
/// </remarks>
public interface INotebookRepository
{
    /// <summary>
    /// The notebook and the role the caller holds on it: <see cref="NotebookRole.Manage"/> for the owner,
    /// otherwise the role of their share, or null when neither applies.
    /// </summary>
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

    Task<bool> SlugExistsAsync(Guid ownerId, string slug, CancellationToken cancellationToken);

    void Add(Notebook notebook);

    void Remove(Notebook notebook);
}

public sealed record NotebookAccess(Notebook Notebook, string OwnerUserName, string OwnerDisplayName, NotebookRole Role);
