using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.ListTrashedPages;

public sealed class ListTrashedPagesQueryHandler(IPageAccessResolver accessResolver, IPageReadStore pageReadStore)
    : IQueryHandler<ListTrashedPagesQuery, Result<PagedResponse<TrashedPageResponse>>>
{
    public async Task<Result<PagedResponse<TrashedPageResponse>>> Handle(ListTrashedPagesQuery query, CancellationToken cancellationToken)
    {
        var grant = await accessResolver.RequireWriteNotebookAsync(query.NotebookId, cancellationToken);
        if (!grant.IsSuccess)
        {
            return grant.Error;
        }

        var totalCount = await pageReadStore.CountTrashRootsAsync(query.NotebookId, cancellationToken);
        var skip = PagePaging.Skip(query.Page, query.PageSize);
        var items =
            totalCount == 0 || skip >= totalCount
                ? []
                : (await pageReadStore.ListTrashRootsAsync(query.NotebookId, skip, query.PageSize, cancellationToken))
                    .Select(TrashedPageResponse.From)
                    .ToList();

        return Result.Success(new PagedResponse<TrashedPageResponse>(items, query.Page, query.PageSize, totalCount));
    }
}
