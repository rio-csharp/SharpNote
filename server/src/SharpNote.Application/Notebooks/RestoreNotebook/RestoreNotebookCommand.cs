using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.RestoreNotebook;

public sealed record RestoreNotebookCommand(Guid NotebookId) : ICommand<Result<NotebookResponse>>;
