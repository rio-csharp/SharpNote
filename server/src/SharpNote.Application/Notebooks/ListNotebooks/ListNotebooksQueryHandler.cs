using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListNotebooks;

public sealed class ListNotebooksQueryHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks)
    : IQueryHandler<ListNotebooksQuery, Result<PagedResponse<NotebookSummaryResponse>>>
{
    public async Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(ListNotebooksQuery query, CancellationToken cancellationToken)
    {
        var owner = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
        if (!owner.IsSuccess)
        {
            return Result.Failure<PagedResponse<NotebookSummaryResponse>>(owner.Error!);
        }

        var totalCount = await notebooks.CountOwnedAsync(owner.Value!.Id, query.Scope, cancellationToken);
        var items = totalCount == 0
            ? []
            : await notebooks.ListOwnedAsync(owner.Value.Id, query.Scope, NotebookPaging.Skip(query.Page, query.PageSize), query.PageSize, cancellationToken);

        return Result.Success(PagedResponse<NotebookSummaryResponse>.From(items, query.Page, query.PageSize, totalCount, NotebookSummaryResponse.From));
    }
}
