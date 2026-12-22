using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.GetNotebook;

public sealed class GetNotebookQueryHandler(INotebookAccessResolver accessResolver)
    : IQueryHandler<GetNotebookQuery, Result<NotebookReadResponse>>
{
    public async Task<Result<NotebookReadResponse>> Handle(GetNotebookQuery query, CancellationToken cancellationToken)
    {
        var access = await accessResolver.RequireReadAsync(query.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.NotFound;
        }

        var accessKind = access.Value.IsOwner ? NotebookAccessKind.Owner : NotebookAccessKind.Shared;
        return Result.Success(NotebookReadResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName, accessKind));
    }
}
