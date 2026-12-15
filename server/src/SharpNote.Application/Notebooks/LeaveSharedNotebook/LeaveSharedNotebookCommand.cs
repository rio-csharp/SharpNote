using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.LeaveSharedNotebook;

public sealed record LeaveSharedNotebookCommand(Guid NotebookId) : ICommand<Result>;
