using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.DeleteNotebook;

public sealed record DeleteNotebookCommand(Guid NotebookId) : ICommand<Result>;
