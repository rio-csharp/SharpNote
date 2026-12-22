using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.CreateNotebook;

public sealed record CreateNotebookCommand(string Title, string? Description = null, string? Icon = null, string? Slug = null)
    : ICommand<Result<NotebookResponse>>;
