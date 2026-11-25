using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.IssueNotebookAccessCode;

public sealed record IssueNotebookAccessCodeCommand(Guid NotebookId) : ICommand<Result<NotebookAccessCodeResponse>>;
