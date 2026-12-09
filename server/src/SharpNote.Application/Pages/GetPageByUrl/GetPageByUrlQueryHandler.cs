using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.GetPageByUrl;

public sealed class GetPageByUrlQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookShareRepository shares,
    INotebookAccessRepository access,
    IAccessSecretService secrets,
    IPageRepository pages
) : IQueryHandler<GetPageByUrlQuery, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(GetPageByUrlQuery query, CancellationToken cancellationToken)
    {
        User? authenticatedUser = null;
        if (currentUser.UserId is not null)
        {
            var actor = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
            if (!actor.IsSuccess)
            {
                return Result.Failure<PageResponse>(actor.Error!);
            }

            authenticatedUser = actor.Value!;
        }

        var owner = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(query.UserName), cancellationToken);
        if (owner is null)
        {
            return Result.Failure<PageResponse>(PageErrors.NotFound);
        }

        var notebook = await notebooks.FindBySlugAsync(owner.Id, NotebookSlug.Normalize(query.NotebookSlug), cancellationToken);
        if (
            notebook is null
            || !await PageAccessResolver.CanReadNotebookAsync(
                authenticatedUser,
                notebook,
                shares,
                access,
                secrets,
                query.Code,
                cancellationToken
            )
        )
        {
            return Result.Failure<PageResponse>(PageErrors.NotFound);
        }

        var page = await pages.FindBySlugAsync(notebook.Id, PageSlug.Normalize(query.PageSlug), cancellationToken);
        if (page is null || page.IsTrashed)
        {
            return Result.Failure<PageResponse>(PageErrors.NotFound);
        }

        return Result.Success(PageResponse.From(page));
    }
}
