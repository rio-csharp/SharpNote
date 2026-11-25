using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks;

public sealed record NotebookSummaryResponse(Guid Id, string OwnerUserName, string OwnerDisplayName, string Slug, string Title, string Visibility, DateTimeOffset UpdatedAtUtc)
{
    public static NotebookSummaryResponse From(NotebookSummaryData notebook)
        => new(
            notebook.Id,
            notebook.OwnerUserName,
            notebook.OwnerDisplayName,
            notebook.Slug,
            notebook.Title,
            NotebookVisibilityNames.ToName(notebook.Visibility),
            notebook.UpdatedAtUtc);
}
