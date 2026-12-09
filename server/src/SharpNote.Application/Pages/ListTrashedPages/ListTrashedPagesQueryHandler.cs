using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;

namespace SharpNote.Application.Pages.ListTrashedPages;

public sealed class ListTrashedPagesQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IPageRepository pages
) : IQueryHandler<ListTrashedPagesQuery, Result<PagedResponse<TrashedPageResponse>>>
{
    public async Task<Result<PagedResponse<TrashedPageResponse>>> Handle(ListTrashedPagesQuery query, CancellationToken cancellationToken)
    {
        var grant = await PageAccessResolver.RequireWriteNotebookAsync(currentUser, users, notebooks, query.NotebookId, cancellationToken);
        if (!grant.IsSuccess)
        {
            return Result.Failure<PagedResponse<TrashedPageResponse>>(grant.Error!);
        }

        var totalCount = await pages.CountTrashRootsAsync(query.NotebookId, cancellationToken);
        var skip = PagePaging.Skip(query.Page, query.PageSize);
        var items =
            totalCount == 0 || skip >= totalCount
                ? []
                : (await pages.ListTrashRootsAsync(query.NotebookId, skip, query.PageSize, cancellationToken))
                    .Select(TrashedPageResponse.From)
                    .ToList();

        return Result.Success(new PagedResponse<TrashedPageResponse>(items, query.Page, query.PageSize, totalCount));
    }
}
