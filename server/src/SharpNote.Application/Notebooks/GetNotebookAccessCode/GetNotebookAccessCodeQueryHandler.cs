using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetNotebookAccessCode;

public sealed class GetNotebookAccessCodeQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookAccessRepository access,
    IAccessSecretService secrets
) : IQueryHandler<GetNotebookAccessCodeQuery, Result<NotebookAccessCodeStatusResponse>>
{
    public async Task<Result<NotebookAccessCodeStatusResponse>> Handle(
        GetNotebookAccessCodeQuery query,
        CancellationToken cancellationToken
    )
    {
        var notebookAccess = await NotebookAccessResolver.RequireManageAsync(
            currentUser,
            users,
            notebooks,
            query.NotebookId,
            cancellationToken
        );
        if (!notebookAccess.IsSuccess)
        {
            return Result.Failure<NotebookAccessCodeStatusResponse>(notebookAccess.Error!);
        }

        var notebook = notebookAccess.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookAccessCodeStatusResponse>(NotebookErrors.NotFound);
        }

        if (notebook.Visibility != NotebookVisibility.Private)
        {
            return Result.Success(NotebookAccessCodeStatusResponse.NotIssued);
        }

        var accessCode = await access.FindAccessCodeAsync(notebook.Id, cancellationToken);
        if (accessCode is null || !accessCode.Enabled || !secrets.TryUnprotect(notebook.Id, accessCode.ProtectedCode, out var code))
        {
            return Result.Success(NotebookAccessCodeStatusResponse.NotIssued);
        }

        return Result.Success(new NotebookAccessCodeStatusResponse(true, code.Reveal(), accessCode.CreatedAtUtc, accessCode.UpdatedAtUtc));
    }
}
