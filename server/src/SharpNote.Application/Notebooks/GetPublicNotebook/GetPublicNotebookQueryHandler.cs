using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetPublicNotebook;

public sealed class GetPublicNotebookQueryHandler(IUserRepository users, INotebookRepository notebooks)
    : IQueryHandler<GetPublicNotebookQuery, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(GetPublicNotebookQuery query, CancellationToken cancellationToken)
    {
        var owner = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(query.UserName), cancellationToken);
        if (owner is null)
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.NotFound);
        }

        var notebook = await notebooks.FindBySlugAsync(owner.Id, NotebookSlug.Normalize(query.Slug), cancellationToken);

        // A private, trashed or unknown notebook is indistinguishable to an anonymous caller.
        return notebook is { IsPubliclyReadable: true }
            ? Result.Success(NotebookResponse.From(notebook, owner.UserName, owner.DisplayName))
            : Result.Failure<NotebookResponse>(NotebookErrors.NotFound);
    }
}
