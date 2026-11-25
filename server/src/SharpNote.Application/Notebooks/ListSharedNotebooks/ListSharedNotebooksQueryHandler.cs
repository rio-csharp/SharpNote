using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListSharedNotebooks;

public sealed class ListSharedNotebooksQueryHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookShareRepository shares)
    : IQueryHandler<ListSharedNotebooksQuery, Result<PagedResponse<NotebookSummaryResponse>>>
{
    public async Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(ListSharedNotebooksQuery query, CancellationToken cancellationToken)
    {
        var recipient = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
        if (!recipient.IsSuccess)
        {
            return Result.Failure<PagedResponse<NotebookSummaryResponse>>(recipient.Error!);
        }

        var totalCount = await shares.CountSharedWithAsync(recipient.Value!.Id, cancellationToken);
        var items = totalCount == 0
            ? []
            : await shares.ListSharedWithAsync(recipient.Value.Id, NotebookPaging.Skip(query.Page, query.PageSize), query.PageSize, cancellationToken);

        return Result.Success(PagedResponse<NotebookSummaryResponse>.From(items, query.Page, query.PageSize, totalCount, NotebookSummaryResponse.From));
    }
}
