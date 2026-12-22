using Microsoft.Extensions.Logging;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.GetNotebookAccessCode;

public sealed class GetNotebookAccessCodeQueryHandler(
    INotebookAccessResolver accessResolver,
    INotebookAccessRepository access,
    IAccessCodeProtector protector,
    ILogger<GetNotebookAccessCodeQueryHandler> logger
) : IQueryHandler<GetNotebookAccessCodeQuery, Result<NotebookAccessCodeStatusResponse>>
{
    public async Task<Result<NotebookAccessCodeStatusResponse>> Handle(
        GetNotebookAccessCodeQuery query,
        CancellationToken cancellationToken
    )
    {
        var notebookAccess = await accessResolver.RequireOwnerAsync(query.NotebookId, cancellationToken);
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
        if (accessCode is null)
        {
            return Result.Success(NotebookAccessCodeStatusResponse.NotIssued);
        }

        if (!protector.TryUnprotect(notebook.Id, accessCode.ProtectedCode, out var code))
        {
            logger.LogWarning("Stored access code for notebook {NotebookId} could not be decrypted.", notebook.Id);
            return Result.Success(new NotebookAccessCodeStatusResponse(true, null, accessCode.CreatedAtUtc, accessCode.UpdatedAtUtc));
        }

        return Result.Success(new NotebookAccessCodeStatusResponse(true, code.Reveal(), accessCode.CreatedAtUtc, accessCode.UpdatedAtUtc));
    }
}
