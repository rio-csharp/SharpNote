using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.GetNotebookAccessCode;

public sealed class GetNotebookAccessCodeQueryHandler(
    INotebookAccessResolver accessResolver,
    INotebookAccessRepository access,
    IAccessCodeProtector protector
) : IQueryHandler<GetNotebookAccessCodeQuery, Result<NotebookAccessCodeStatusResponse>>
{
    public async Task<Result<NotebookAccessCodeStatusResponse>> Handle(
        GetNotebookAccessCodeQuery query,
        CancellationToken cancellationToken
    )
    {
        var notebookAccess = await accessResolver.RequireManageAsync(query.NotebookId, cancellationToken);
        if (!notebookAccess.IsSuccess)
        {
            return notebookAccess.Error;
        }

        var notebook = notebookAccess.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.NotFound;
        }

        if (!notebook.SupportsAccessCode)
        {
            return Result.Success(NotebookAccessCodeStatusResponse.NotIssued);
        }

        var accessCode = await access.FindAccessCodeAsync(notebook.Id, cancellationToken);
        if (accessCode is null || !accessCode.Enabled || !protector.TryUnprotect(notebook.Id, accessCode.ProtectedCode, out var code))
        {
            return Result.Success(NotebookAccessCodeStatusResponse.NotIssued);
        }

        return Result.Success(new NotebookAccessCodeStatusResponse(true, code.Reveal(), accessCode.CreatedAtUtc, accessCode.UpdatedAtUtc));
    }
}
