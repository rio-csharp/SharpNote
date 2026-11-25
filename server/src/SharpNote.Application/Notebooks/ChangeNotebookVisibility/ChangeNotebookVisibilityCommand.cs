using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.ChangeNotebookVisibility;

public sealed record ChangeNotebookVisibilityCommand(Guid NotebookId, string Visibility) : ICommand<Result<NotebookResponse>>;
