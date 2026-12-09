using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListSharedNotebooks;

public sealed class ListSharedNotebooksQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookShareRepository shares
) : IQueryHandler<ListSharedNotebooksQuery, Result<PagedResponse<NotebookSummaryResponse>>>
{
    public async Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(
        ListSharedNotebooksQuery query,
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

        var recipient = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
        if (!recipient.IsSuccess)
        {
            return Result.Failure<PagedResponse<NotebookSummaryResponse>>(recipient.Error!);
        }

        var search = NotebookInput.NormalizeSearch(query.Search);
        var skip = NotebookPaging.Skip(query.Page, query.PageSize);
        var totalCount = await shares.CountSharedWithAsync(recipient.Value!.Id, search, cancellationToken);
        var items =
            skip >= totalCount
                ? []
                : await shares.ListSharedWithAsync(recipient.Value.Id, search, sort, skip, query.PageSize, cancellationToken);

        return Result.Success(
            PagedResponse<NotebookSummaryResponse>.From(items, query.Page, query.PageSize, totalCount, NotebookSummaryResponse.From)
        );
    }
}
