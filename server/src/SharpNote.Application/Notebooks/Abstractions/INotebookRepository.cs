using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

/// <remarks>
/// <see cref="Add"/> and <see cref="Remove"/> only stage their change: the caller must commit the unit of work.
/// </remarks>
public interface INotebookRepository
{
    Task<Notebook?> FindOwnedAsync(Guid ownerId, Guid notebookId, CancellationToken cancellationToken);

    /// <summary>
    /// The notebook and the role the caller holds on it: <see cref="NotebookRole.Manage"/> for the owner,
    /// otherwise the role of their share, or null when neither applies.
    /// </summary>
    Task<NotebookAccess?> FindAccessibleAsync(Guid userId, Guid notebookId, CancellationToken cancellationToken);

    Task<Notebook?> FindBySlugAsync(Guid ownerId, string slug, CancellationToken cancellationToken);

    Task<bool> SlugExistsAsync(Guid ownerId, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotebookSummaryData>> ListOwnedAsync(Guid ownerId, NotebookListScope scope, int skip, int take, CancellationToken cancellationToken);

    Task<int> CountOwnedAsync(Guid ownerId, NotebookListScope scope, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotebookSummaryData>> ListPublicAsync(int skip, int take, CancellationToken cancellationToken);

    Task<int> CountPublicAsync(CancellationToken cancellationToken);

    void Add(Notebook notebook);

    void Remove(Notebook notebook);
}

public sealed record NotebookSummaryData(Guid Id, string OwnerUserName, string OwnerDisplayName, string Slug, string Title, NotebookVisibility Visibility, DateTimeOffset UpdatedAtUtc);

public sealed record NotebookAccess(Notebook Notebook, string OwnerUserName, string OwnerDisplayName, NotebookRole Role);
