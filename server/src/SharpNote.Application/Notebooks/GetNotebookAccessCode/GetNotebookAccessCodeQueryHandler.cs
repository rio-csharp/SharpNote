using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.GetNotebookAccessCode;

public sealed class GetNotebookAccessCodeQueryHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, INotebookAccessRepository access)
    : IQueryHandler<GetNotebookAccessCodeQuery, Result<NotebookAccessCodeStatusResponse>>
{
    public async Task<Result<NotebookAccessCodeStatusResponse>> Handle(GetNotebookAccessCodeQuery query, CancellationToken cancellationToken)
    {
        var notebookAccess = await NotebookAccessResolver.RequireManageAsync(currentUser, users, notebooks, query.NotebookId, cancellationToken);
        if (!notebookAccess.IsSuccess)
        {
            return Result.Failure<NotebookAccessCodeStatusResponse>(notebookAccess.Error!);
        }

        var notebook = notebookAccess.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookAccessCodeStatusResponse>(NotebookErrors.NotFound);
        }

        var accessCode = await access.FindAccessCodeAsync(notebook.Id, cancellationToken);

        return Result.Success(accessCode is null
            ? NotebookAccessCodeStatusResponse.NotIssued
            : new NotebookAccessCodeStatusResponse(accessCode.Enabled, accessCode.Enabled ? accessCode.Code.Reveal() : null, accessCode.CreatedAtUtc, accessCode.UpdatedAtUtc));
    }
}
