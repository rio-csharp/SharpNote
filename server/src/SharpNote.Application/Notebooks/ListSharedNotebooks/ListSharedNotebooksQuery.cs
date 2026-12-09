using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.ListSharedNotebooks;

public sealed record ListSharedNotebooksQuery(int Page, int PageSize, string? Search = null, string? Sort = null)
    : IQuery<Result<PagedResponse<NotebookSummaryResponse>>>;
