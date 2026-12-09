using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListSharedNotebooks;

public sealed class ListSharedNotebooksQueryHandler(ICurrentUserService currentUser, INotebookShareReadStore shareReadStore)
    : IQueryHandler<ListSharedNotebooksQuery, Result<PagedResponse<NotebookSummaryResponse>>>
{
    public async Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(
        ListSharedNotebooksQuery query,
        CancellationToken cancellationToken
    )
    {
        if (!NotebookSortNames.TryParseOptional(query.Sort, out var sort))
        {
            return NotebookErrors.InvalidSort;
        }

        var recipient = await currentUser.RequireAsync(cancellationToken);
        if (!recipient.IsSuccess)
        {
            return recipient.Error;
        }

        var search = NotebookInput.NormalizeSearch(query.Search);
        var skip = NotebookPaging.Skip(query.Page, query.PageSize);
        var totalCount = await shareReadStore.CountSharedWithAsync(recipient.Value!.Id, search, cancellationToken);
        var items =
            skip >= totalCount
                ? []
                : await shareReadStore.ListSharedWithAsync(recipient.Value.Id, search, sort, skip, query.PageSize, cancellationToken);

        return Result.Success(
            PagedResponse<NotebookSummaryResponse>.From(items, query.Page, query.PageSize, totalCount, NotebookSummaryResponse.From)
        );
    }
}
