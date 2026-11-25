namespace SharpNote.Application.Notebooks.CreateNotebook;

public sealed record CreateNotebookRequest(string Title, string? Description, string Slug, string? Visibility = null);
