using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

/// <remarks>
/// <see cref="Add"/> and <see cref="Remove"/> only stage their change: the caller must commit the unit of work.
/// </remarks>
public interface INotebookRepository
{
    /// <summary>
    /// The notebook and the share role the caller holds on it (or null when the caller is the owner),
    /// or null when the caller is neither the owner nor a share recipient.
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

public sealed record NotebookAccess(Notebook Notebook, string OwnerUserName, string OwnerDisplayName, NotebookRole? ShareRole);
