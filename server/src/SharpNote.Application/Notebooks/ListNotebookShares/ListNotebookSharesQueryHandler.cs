using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.ListNotebookShares;

public sealed class ListNotebookSharesQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookShareRepository shares
) : IQueryHandler<ListNotebookSharesQuery, Result<IReadOnlyList<NotebookShareResponse>>>
{
    public async Task<Result<IReadOnlyList<NotebookShareResponse>>> Handle(
        ListNotebookSharesQuery query,
        CancellationToken cancellationToken
    )
    {
        var access = await NotebookAccessResolver.RequireManageAsync(currentUser, users, notebooks, query.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<NotebookShareResponse>>(access.Error!);
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<IReadOnlyList<NotebookShareResponse>>(NotebookErrors.NotFound);
        }

        var data = await shares.ListForNotebookAsync(notebook.Id, cancellationToken);

        return Result.Success<IReadOnlyList<NotebookShareResponse>>(
            data.Select(share => new NotebookShareResponse(
                    share.NotebookId,
                    share.Recipient,
                    NotebookRoleNames.ToName(share.Role),
                    share.GrantedAtUtc,
                    share.IsPending
                ))
                .ToList()
        );
    }
}
