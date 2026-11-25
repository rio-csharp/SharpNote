using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.ListNotebooks;

public sealed record ListNotebooksQuery(NotebookListScope Scope, int Page, int PageSize) : IQuery<Result<PagedResponse<NotebookSummaryResponse>>>;
