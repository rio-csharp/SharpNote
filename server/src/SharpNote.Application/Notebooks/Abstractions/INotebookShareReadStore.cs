using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public interface INotebookShareReadStore
{
    Task<bool> IsSharedWithAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken);

    Task<NotebookRole?> FindRoleAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken);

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
