using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks;

public sealed record NotebookReadResponse(
    Guid Id,
    string OwnerUserName,
    string OwnerDisplayName,
    string Slug,
    string Title,
    string? Description,
    string? Icon,
    string Visibility,
    string AccessKind,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc
)
{
    public static NotebookReadResponse From(
        Notebook notebook,
        string ownerUserName,
        string ownerDisplayName,
        NotebookAccessKind accessKind
    ) =>
        new(
            notebook.Id,
            ownerUserName,
            ownerDisplayName,
            notebook.Slug,
            notebook.Title,
            notebook.Description,
            notebook.Icon,
            NotebookVisibilityNames.ToName(notebook.Visibility),
            NotebookAccessNames.ToName(accessKind),
            notebook.CreatedAtUtc,
            notebook.UpdatedAtUtc
        );
}
