using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.RevokeNotebookShare;

public sealed record RevokeNotebookShareCommand(Guid NotebookId, string Recipient) : ICommand<Result>;
