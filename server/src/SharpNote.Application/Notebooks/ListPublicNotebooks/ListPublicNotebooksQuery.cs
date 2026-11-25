using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.ListPublicNotebooks;

public sealed record ListPublicNotebooksQuery(int Page, int PageSize) : IQuery<Result<PagedResponse<NotebookSummaryResponse>>>;
