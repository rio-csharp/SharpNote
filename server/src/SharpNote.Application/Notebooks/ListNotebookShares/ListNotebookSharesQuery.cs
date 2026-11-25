using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.ListNotebookShares;

public sealed record ListNotebookSharesQuery(Guid NotebookId) : IQuery<Result<IReadOnlyList<NotebookShareResponse>>>;
