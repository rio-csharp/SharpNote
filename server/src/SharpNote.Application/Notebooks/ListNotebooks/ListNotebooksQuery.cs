using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.ListNotebooks;

public sealed record ListNotebooksQuery(NotebookListScope Scope, int Page, int PageSize, string? Search = null, string? Sort = null)
    : IQuery<Result<PagedResponse<NotebookSummaryResponse>>>;
