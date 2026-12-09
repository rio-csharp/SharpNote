using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.GetNotebook;

public sealed class GetNotebookQueryHandler(INotebookAccessResolver accessResolver)
    : IQueryHandler<GetNotebookQuery, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(GetNotebookQuery query, CancellationToken cancellationToken)
    {
        var access = await accessResolver.RequireReadAsync(query.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebook = access.Value!.Notebook;

        return notebook.IsTrashed
            ? NotebookErrors.NotFound
            : Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
