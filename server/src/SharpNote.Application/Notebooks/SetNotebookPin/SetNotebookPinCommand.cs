using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.SetNotebookPin;

public sealed record SetNotebookPinCommand(Guid NotebookId, bool IsPinned) : ICommand<Result>;
