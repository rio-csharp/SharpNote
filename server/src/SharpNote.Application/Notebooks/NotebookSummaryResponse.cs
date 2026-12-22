using System.Text.Json.Serialization;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks;

public sealed record NotebookSummaryResponse(
    Guid Id,
    string OwnerUserName,
    string OwnerDisplayName,
    string Slug,
    string Title,
    string? Description,
    string? Icon,
    string Visibility,
    DateTimeOffset LastActivityAtUtc,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? IsPinned = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? TrashedAtUtc = null
)
{
    public static NotebookSummaryResponse From(NotebookSummaryData notebook) =>
        new(
            notebook.Id,
            notebook.OwnerUserName,
            notebook.OwnerDisplayName,
            notebook.Slug,
            notebook.Title,
            notebook.Description,
            notebook.Icon,
            NotebookVisibilityNames.ToName(notebook.Visibility),
            notebook.LastActivityAtUtc,
            notebook.IsPinned,
            notebook.TrashedAtUtc
        );
}
