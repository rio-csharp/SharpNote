using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

/// <remarks>
/// <see cref="Add"/> and <see cref="Remove"/> only stage their change: the caller must commit the unit of work.
/// </remarks>
public interface INotebookShareRepository
{
    Task<bool> IsSharedWithAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken);

    Task<NotebookShare?> FindAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken);

    Task<NotebookShare?> FindByIdentifierAsync(Guid notebookId, string recipientIdentifier, CancellationToken cancellationToken);

    Task<NotebookShare?> FindByIdAsync(Guid notebookId, Guid shareId, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotebookInvitationData>> ListPendingInvitationsAsync(
        Guid recipientId,
        IReadOnlyCollection<string> recipientIdentifiers,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<NotebookShareData>> ListForNotebookAsync(Guid notebookId, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotebookSummaryData>> ListSharedWithAsync(
        Guid recipientId,
        string? search,
        NotebookSort? sort,
        int skip,
        int take,
        CancellationToken cancellationToken
    );

    Task<int> CountSharedWithAsync(Guid recipientId, string? search, CancellationToken cancellationToken);

    void Add(NotebookShare share);

    void Remove(NotebookShare share);

    Task DeleteAllForNotebookAsync(Guid notebookId, CancellationToken cancellationToken);
}

public sealed record NotebookShareData(Guid NotebookId, string Recipient, NotebookRole Role, DateTimeOffset GrantedAtUtc, bool IsPending);

public sealed record NotebookInvitationData(
    Guid Id,
    Guid NotebookId,
    string Title,
    string OwnerUserName,
    string OwnerDisplayName,
    NotebookRole Role
);
