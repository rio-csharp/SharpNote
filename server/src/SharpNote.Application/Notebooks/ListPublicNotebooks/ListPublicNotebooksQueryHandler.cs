using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListPublicNotebooks;

public sealed class ListPublicNotebooksQueryHandler(INotebookRepository notebooks)
    : IQueryHandler<ListPublicNotebooksQuery, Result<PagedResponse<NotebookSummaryResponse>>>
{
    public async Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(ListPublicNotebooksQuery query, CancellationToken cancellationToken)
    {
        var totalCount = await notebooks.CountPublicAsync(cancellationToken);
        var items = totalCount == 0
            ? []
            : await notebooks.ListPublicAsync(NotebookPaging.Skip(query.Page, query.PageSize), query.PageSize, cancellationToken);

        return Result.Success(PagedResponse<NotebookSummaryResponse>.From(items, query.Page, query.PageSize, totalCount, NotebookSummaryResponse.From));
    }
}
