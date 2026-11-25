using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.RenameNotebook;

public sealed record RenameNotebookCommand(Guid NotebookId, string Slug) : ICommand<Result<NotebookResponse>>;
