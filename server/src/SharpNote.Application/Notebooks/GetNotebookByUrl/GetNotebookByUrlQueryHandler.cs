using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetNotebookByUrl;

public sealed class GetNotebookByUrlQueryHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    INotebookReadStore notebookReadStore,
    INotebookReadAccessEvaluator readAccessEvaluator
) : IQueryHandler<GetNotebookByUrlQuery, Result<NotebookReadResponse>>
{
    public async Task<Result<NotebookReadResponse>> Handle(GetNotebookByUrlQuery query, CancellationToken cancellationToken)
    {
        var authenticatedUser = await currentUser.ResolveOptionalAsync(cancellationToken);
        if (!authenticatedUser.IsSuccess)
        {
            return authenticatedUser.Error;
        }

        var owner = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(query.UserName), cancellationToken);
        if (owner is null)
        {
            return NotebookErrors.NotFound;
        }

        var notebook = await notebookReadStore.FindBySlugAsync(owner.Id, NotebookSlug.Normalize(query.Slug), cancellationToken);
        if (notebook is null || notebook.IsTrashed)
        {
            return NotebookErrors.NotFound;
        }

        var access = await readAccessEvaluator.EvaluateAsync(authenticatedUser.Value, notebook, query.Code, cancellationToken);
        return access is { } granted
            ? Result.Success(NotebookReadResponse.From(notebook, owner.UserName, owner.DisplayName, granted))
            : NotebookErrors.NotFound;
    }
}
