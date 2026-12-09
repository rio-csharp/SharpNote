using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;

namespace SharpNote.Application.Pages.GetNotebookPageTree;

public sealed class GetNotebookPageTreeQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookShareRepository shares,
    INotebookAccessRepository access,
    IAccessSecretService secrets,
    IPageRepository pages
) : IQueryHandler<GetNotebookPageTreeQuery, Result<IReadOnlyList<PageTreeNodeResponse>>>
{
    public async Task<Result<IReadOnlyList<PageTreeNodeResponse>>> Handle(
        GetNotebookPageTreeQuery query,
        CancellationToken cancellationToken
    )
    {
        var notebook = await PageAccessResolver.RequireReadNotebookAsync(
            currentUser,
            users,
            notebooks,
            shares,
            access,
            secrets,
            query.NotebookId,
            query.Code,
            cancellationToken
        );
        if (!notebook.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<PageTreeNodeResponse>>(notebook.Error!);
        }

        var activePages = await pages.ListActiveByNotebookAsync(notebook.Value!.Id, cancellationToken);
        return Result.Success(PageTreeNodeResponse.BuildTree(activePages));
    }
}
