using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetPublicNotebook;

public sealed class GetPublicNotebookQueryHandler(IUserRepository users, INotebookReadStore notebookReadStore)
    : IQueryHandler<GetPublicNotebookQuery, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(GetPublicNotebookQuery query, CancellationToken cancellationToken)
    {
        var owner = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(query.UserName), cancellationToken);
        if (owner is null)
        {
            return NotebookErrors.NotFound;
        }

        var notebook = await notebookReadStore.FindBySlugAsync(owner.Id, NotebookSlug.Normalize(query.Slug), cancellationToken);

        return notebook is { IsPubliclyReadable: true }
            ? Result.Success(NotebookResponse.From(notebook, owner.UserName, owner.DisplayName))
            : NotebookErrors.NotFound;
    }
}
