namespace SharpNote.Application.Notebooks.Abstractions;

public interface INotebookShareReadStore
{
    Task<bool> ExistsAsync(Guid notebookId, Guid recipientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotebookShareData>> ListForNotebookAsync(Guid notebookId, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotebookSummaryData>> ListSharedWithAsync(
        Guid recipientId,
        string? search,
        int skip,
        int take,
        CancellationToken cancellationToken
    );

    Task<int> CountSharedWithAsync(Guid recipientId, string? search, CancellationToken cancellationToken);
}

public sealed record NotebookShareData(Guid NotebookId, string Recipient, DateTimeOffset GrantedAtUtc);
