using SharpNote.Domain.Pages;

namespace SharpNote.Application.Search.Abstractions;

public sealed record SearchHitData(
    Guid NotebookId,
    string NotebookTitle,
    string NotebookSlug,
    string OwnerUserName,
    Guid PageId,
    string PageSlug,
    string PageTitle,
    PageKind PageKind,
    bool IsArchived,
    Guid? BlockId,
    string? BlockType,
    string MatchedText,
    DateTimeOffset UpdatedAtUtc
);

public interface ISearchReadStore
{
    Task<IReadOnlyList<SearchHitData>> SearchNotebookAsync(
        Guid notebookId,
        string query,
        bool includeArchived,
        int limit,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<SearchHitData>> SearchAccessibleAsync(
        Guid userId,
        string query,
        bool includeArchived,
        int limit,
        CancellationToken cancellationToken
    );
}
