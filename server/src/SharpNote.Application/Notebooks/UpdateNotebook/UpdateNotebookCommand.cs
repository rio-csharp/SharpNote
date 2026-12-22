using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.UpdateNotebook;

public sealed record UpdateNotebookCommand(Guid NotebookId, string Title, string? Description = null, string? Icon = null)
    : ICommand<Result<NotebookResponse>>;
