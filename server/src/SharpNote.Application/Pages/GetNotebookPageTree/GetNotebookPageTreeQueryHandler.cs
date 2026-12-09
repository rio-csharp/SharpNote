using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;

namespace SharpNote.Application.Pages.GetNotebookPageTree;

public sealed class GetNotebookPageTreeQueryHandler(IPageAccessResolver accessResolver, IPageReadStore pageReadStore)
    : IQueryHandler<GetNotebookPageTreeQuery, Result<IReadOnlyList<PageTreeNodeResponse>>>
{
    public async Task<Result<IReadOnlyList<PageTreeNodeResponse>>> Handle(
        GetNotebookPageTreeQuery query,
        CancellationToken cancellationToken
    )
    {
        var notebook = await accessResolver.RequireReadNotebookAsync(query.NotebookId, query.Code, cancellationToken);
        if (!notebook.IsSuccess)
        {
            return notebook.Error;
        }

        var activePages = await pageReadStore.ListActiveByNotebookAsync(notebook.Value!.Id, cancellationToken);
        return Result.Success(PageHierarchy.BuildTree(activePages));
    }
}
