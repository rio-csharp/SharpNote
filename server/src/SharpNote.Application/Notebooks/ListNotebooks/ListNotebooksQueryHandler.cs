using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListNotebooks;

public sealed class ListNotebooksQueryHandler(ICurrentUserService currentUser, INotebookReadStore notebookReadStore)
    : IQueryHandler<ListNotebooksQuery, Result<PagedResponse<NotebookSummaryResponse>>>
{
    public async Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(ListNotebooksQuery query, CancellationToken cancellationToken)
    {
        if (!NotebookSortNames.TryParseOptional(query.Sort, out var sort))
        {
            return NotebookErrors.InvalidSort;
        }

        var owner = await currentUser.RequireAsync(cancellationToken);
        if (!owner.IsSuccess)
        {
            return owner.Error;
        }

        var search = NotebookInput.NormalizeSearch(query.Search);
        var skip = NotebookPaging.Skip(query.Page, query.PageSize);
        var totalCount = await notebookReadStore.CountOwnedAsync(owner.Value!.Id, query.Scope, search, cancellationToken);
        var items =
            skip >= totalCount
                ? []
                : await notebookReadStore.ListOwnedAsync(
                    owner.Value.Id,
                    query.Scope,
                    search,
                    sort,
                    skip,
                    query.PageSize,
                    cancellationToken
                );

        return Result.Success(
            PagedResponse<NotebookSummaryResponse>.From(items, query.Page, query.PageSize, totalCount, NotebookSummaryResponse.From)
        );
    }
}
