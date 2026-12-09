using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.GetPageByUrl;

public sealed class GetPageByUrlQueryHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    INotebookReadStore notebookReadStore,
    INotebookReadAccessEvaluator readAccessEvaluator,
    IPageReadStore pageReadStore
) : IQueryHandler<GetPageByUrlQuery, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(GetPageByUrlQuery query, CancellationToken cancellationToken)
    {
        var authenticatedUser = await currentUser.ResolveOptionalAsync(cancellationToken);
        if (!authenticatedUser.IsSuccess)
        {
            return authenticatedUser.Error;
        }

        var owner = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(query.UserName), cancellationToken);
        if (owner is null)
        {
            return PageErrors.NotFound;
        }

        var notebook = await notebookReadStore.FindBySlugAsync(owner.Id, NotebookSlug.Normalize(query.NotebookSlug), cancellationToken);
        if (
            notebook is null
            || await readAccessEvaluator.EvaluateAsync(authenticatedUser.Value, notebook, query.Code, cancellationToken) is null
        )
        {
            return PageErrors.NotFound;
        }

        var page = await pageReadStore.FindBySlugAsync(notebook.Id, PageSlug.Normalize(query.PageSlug), cancellationToken);
        if (page is null || page.IsTrashed)
        {
            return PageErrors.NotFound;
        }

        return Result.Success(PageResponse.From(page));
    }
}
