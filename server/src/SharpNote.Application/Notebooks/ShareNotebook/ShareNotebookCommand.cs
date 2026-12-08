using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.ShareNotebook;

public sealed record ShareNotebookCommand(Guid NotebookId, string Recipient, string Role) : ICommand<Result<NotebookShareResponse>>;
