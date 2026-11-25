using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.GetNotebook;

public sealed class GetNotebookQueryHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks)
    : IQueryHandler<GetNotebookQuery, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(GetNotebookQuery query, CancellationToken cancellationToken)
    {
        var access = await NotebookAccessResolver.RequireReadAsync(currentUser, users, notebooks, query.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return Result.Failure<NotebookResponse>(access.Error!);
        }

        var notebook = access.Value!.Notebook;

        // The owner reads active notebooks by id; trashed ones are reached through the trash listing.
        return notebook.IsTrashed
            ? Result.Failure<NotebookResponse>(NotebookErrors.NotFound)
            : Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
