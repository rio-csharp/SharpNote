using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks;

public sealed record NotebookReadResponse(
    Guid Id,
    string OwnerUserName,
    string OwnerDisplayName,
    string Slug,
    string Title,
    string? Description,
    string Visibility,
    string Access,
    string? Role,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc
)
{
    public static NotebookReadResponse From(Notebook notebook, string ownerUserName, string ownerDisplayName, NotebookReadAccess access) =>
        new(
            notebook.Id,
            ownerUserName,
            ownerDisplayName,
            notebook.Slug,
            notebook.Title,
            notebook.Description,
            NotebookVisibilityNames.ToName(notebook.Visibility),
            NotebookAccessNames.ToName(access.Kind),
            access.Role is { } role ? NotebookRoleNames.ToName(role) : null,
            notebook.CreatedAtUtc,
            notebook.UpdatedAtUtc
        );
}
