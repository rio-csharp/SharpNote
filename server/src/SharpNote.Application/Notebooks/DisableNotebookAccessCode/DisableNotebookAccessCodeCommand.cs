using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.DisableNotebookAccessCode;

public sealed record DisableNotebookAccessCodeCommand(Guid NotebookId) : ICommand<Result>;
