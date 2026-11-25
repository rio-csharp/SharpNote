using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.TrashNotebook;

public sealed record TrashNotebookCommand(Guid NotebookId) : ICommand<Result>;
