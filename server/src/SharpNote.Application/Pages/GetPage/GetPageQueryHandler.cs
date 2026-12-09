using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;

namespace SharpNote.Application.Pages.GetPage;

public sealed class GetPageQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookShareRepository shares,
    INotebookAccessRepository access,
    IAccessSecretService secrets,
    IPageRepository pages
) : IQueryHandler<GetPageQuery, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(GetPageQuery query, CancellationToken cancellationToken)
    {
        var page = await PageAccessResolver.RequireReadPageAsync(
            currentUser,
            users,
            notebooks,
            shares,
            access,
            secrets,
            pages,
            query.PageId,
            query.Code,
            cancellationToken
        );

        return page.IsSuccess ? Result.Success(PageResponse.From(page.Value!)) : Result.Failure<PageResponse>(page.Error!);
    }
}
