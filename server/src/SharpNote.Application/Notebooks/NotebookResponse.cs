using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks;

public sealed record NotebookResponse(
    Guid Id,
    string OwnerUserName,
    string OwnerDisplayName,
    string Slug,
    string Title,
    string? Description,
    string Visibility,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc
)
{
    public static NotebookResponse From(Notebook notebook, string ownerUserName, string ownerDisplayName) =>
        new(
            notebook.Id,
            ownerUserName,
            ownerDisplayName,
            notebook.Slug,
            notebook.Title,
            notebook.Description,
            NotebookVisibilityNames.ToName(notebook.Visibility),
            notebook.CreatedAtUtc,
            notebook.UpdatedAtUtc
        );
}
