using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.IssueNotebookAccessCode;

/// <remarks>
/// Setting and rotating are the same operation: the previous code is replaced and the new plaintext is
/// returned exactly once, in this response.
/// </remarks>
public sealed class IssueNotebookAccessCodeCommandHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, INotebookAccessRepository access, IAccessSecretService secrets, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : ICommandHandler<IssueNotebookAccessCodeCommand, Result<NotebookAccessCodeResponse>>
{
    public async Task<Result<NotebookAccessCodeResponse>> Handle(IssueNotebookAccessCodeCommand command, CancellationToken cancellationToken)
    {
        var notebookAccess = await NotebookAccessResolver.RequireManageAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken);
        if (!notebookAccess.IsSuccess)
        {
            return Result.Failure<NotebookAccessCodeResponse>(notebookAccess.Error!);
        }

        var notebook = notebookAccess.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookAccessCodeResponse>(NotebookErrors.InTrash);
        }

        var issued = secrets.IssueCode();
        var nowUtc = timeProvider.GetUtcNow();
        var current = await access.FindAccessCodeAsync(notebook.Id, cancellationToken);

        if (current is null)
        {
            access.AddAccessCode(NotebookAccessCode.Issue(notebook.Id, issued.Hash, nowUtc));
        }
        else
        {
            current.Rotate(issued.Hash, nowUtc);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is UniqueConstraintViolationException or ConcurrencyConflictException)
        {
            // Another request issued or rotated the code first, so this plaintext would never have opened anything.
            return Result.Failure<NotebookAccessCodeResponse>(CommonErrors.ConcurrencyConflict);
        }

        return Result.Success(new NotebookAccessCodeResponse(issued.Value, nowUtc));
    }
}
