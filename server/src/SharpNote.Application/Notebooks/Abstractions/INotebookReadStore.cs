using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

/// <remarks>
/// Read-only, untracked notebook queries and catalog projections.
/// </remarks>
public interface INotebookReadStore
{
    Task<Notebook?> FindByIdAsync(Guid notebookId, CancellationToken cancellationToken);

    Task<Notebook?> FindBySlugAsync(Guid ownerId, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotebookSummaryData>> ListOwnedAsync(
        Guid ownerId,
        NotebookListScope scope,
        string? search,
        NotebookSort? sort,
        int skip,
        int take,
        CancellationToken cancellationToken
    );

    Task<int> CountOwnedAsync(Guid ownerId, NotebookListScope scope, string? search, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotebookSummaryData>> ListPublicAsync(
        string? search,
        NotebookSort? sort,
        int skip,
        int take,
        CancellationToken cancellationToken
    );

    Task<int> CountPublicAsync(string? search, CancellationToken cancellationToken);
}

public sealed record NotebookSummaryData(
    Guid Id,
    string OwnerUserName,
    string OwnerDisplayName,
    string Slug,
    string Title,
    NotebookVisibility Visibility,
    DateTimeOffset UpdatedAtUtc,
    string? Description = null,
    NotebookRole? Role = null
);
