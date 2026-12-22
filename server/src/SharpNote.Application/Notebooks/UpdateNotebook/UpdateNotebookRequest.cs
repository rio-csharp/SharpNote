namespace SharpNote.Application.Notebooks.UpdateNotebook;

public sealed record UpdateNotebookRequest(string Title, string? Description = null, string? Icon = null);
