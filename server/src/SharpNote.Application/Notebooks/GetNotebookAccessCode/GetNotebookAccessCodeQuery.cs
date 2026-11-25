using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.GetNotebookAccessCode;

public sealed record GetNotebookAccessCodeQuery(Guid NotebookId) : IQuery<Result<NotebookAccessCodeStatusResponse>>;
