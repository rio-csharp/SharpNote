using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListPublicNotebooks;

public sealed class ListPublicNotebooksQueryHandler(INotebookReadStore notebookReadStore)
    : IQueryHandler<ListPublicNotebooksQuery, Result<PagedResponse<NotebookSummaryResponse>>>
{
    public async Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(
        ListPublicNotebooksQuery query,
        CancellationToken cancellationToken
    )
    {
        if (!NotebookSortNames.TryParseOptional(query.Sort, out var sort))
        {
            return NotebookErrors.InvalidSort;
        }

        var search = NotebookInput.NormalizeSearch(query.Search);
        var skip = NotebookPaging.Skip(query.Page, query.PageSize);
        var totalCount = await notebookReadStore.CountPublicAsync(search, cancellationToken);
        var items =
            skip >= totalCount ? [] : await notebookReadStore.ListPublicAsync(search, sort, skip, query.PageSize, cancellationToken);

        return Result.Success(
            PagedResponse<NotebookSummaryResponse>.From(items, query.Page, query.PageSize, totalCount, NotebookSummaryResponse.From)
        );
    }
}
