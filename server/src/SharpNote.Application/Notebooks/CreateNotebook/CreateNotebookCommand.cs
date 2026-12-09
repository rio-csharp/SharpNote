using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.CreateNotebook;

public sealed record CreateNotebookCommand(string Title, string? Description, string Slug, string? Visibility = null)
    : ICommand<Result<NotebookResponse>>;
