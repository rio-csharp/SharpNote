using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListPublicNotebooks;

public sealed class ListPublicNotebooksQueryHandler(INotebookRepository notebooks)
    : IQueryHandler<ListPublicNotebooksQuery, Result<PagedResponse<NotebookSummaryResponse>>>
{
    public async Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(
        ListPublicNotebooksQuery query,
        CancellationToken cancellationToken
    )
    {
        NotebookSort? sort = null;
        if (query.Sort is not null)
        {
            if (!NotebookSortNames.TryParse(query.Sort, out var parsedSort))
            {
                return Result.Failure<PagedResponse<NotebookSummaryResponse>>(NotebookErrors.InvalidSort);
            }

            sort = parsedSort;
        }

        var search = NotebookInput.NormalizeSearch(query.Search);
        var skip = NotebookPaging.Skip(query.Page, query.PageSize);
        var totalCount = await notebooks.CountPublicAsync(search, cancellationToken);
        var items = skip >= totalCount ? [] : await notebooks.ListPublicAsync(search, sort, skip, query.PageSize, cancellationToken);

        return Result.Success(
            PagedResponse<NotebookSummaryResponse>.From(items, query.Page, query.PageSize, totalCount, NotebookSummaryResponse.From)
        );
    }
}
