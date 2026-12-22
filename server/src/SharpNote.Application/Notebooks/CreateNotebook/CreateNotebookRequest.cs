namespace SharpNote.Application.Notebooks.CreateNotebook;

public sealed record CreateNotebookRequest(string Title, string? Description = null, string? Icon = null, string? Slug = null);
