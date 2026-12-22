using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.ListTrashedPages;

public sealed class ListTrashedPagesQueryHandler(IPageAccessResolver accessResolver, IPageReadStore pageReadStore)
    : IQueryHandler<ListTrashedPagesQuery, Result<PagedResponse<TrashedPageResponse>>>
{
    public async Task<Result<PagedResponse<TrashedPageResponse>>> Handle(ListTrashedPagesQuery query, CancellationToken cancellationToken)
    {
        var notebook = await accessResolver.RequireWriteNotebookAsync(query.NotebookId, cancellationToken);
        if (!notebook.IsSuccess)
        {
            return notebook.Error;
        }

        var notebookId = notebook.Value!.Notebook.Id;
        var skip = Paging.Skip(query.Page, query.PageSize);
        var totalCount = await pageReadStore.CountTrashRootsAsync(notebookId, cancellationToken);
        var items = skip >= totalCount ? [] : await pageReadStore.ListTrashRootsAsync(notebookId, skip, query.PageSize, cancellationToken);

        return Result.Success(new PagedResponse<TrashedPageResponse>(items, query.Page, query.PageSize, totalCount));
    }
}
