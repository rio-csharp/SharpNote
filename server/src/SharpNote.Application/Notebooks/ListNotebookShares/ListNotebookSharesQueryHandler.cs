using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ListNotebookShares;

public sealed class ListNotebookSharesQueryHandler(INotebookAccessResolver accessResolver, INotebookShareReadStore shareReadStore)
    : IQueryHandler<ListNotebookSharesQuery, Result<IReadOnlyList<NotebookShareResponse>>>
{
    public async Task<Result<IReadOnlyList<NotebookShareResponse>>> Handle(
        ListNotebookSharesQuery query,
        CancellationToken cancellationToken
    )
    {
        var access = await accessResolver.RequireManageAsync(query.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.NotFound;
        }

        var data = await shareReadStore.ListForNotebookAsync(notebook.Id, cancellationToken);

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
