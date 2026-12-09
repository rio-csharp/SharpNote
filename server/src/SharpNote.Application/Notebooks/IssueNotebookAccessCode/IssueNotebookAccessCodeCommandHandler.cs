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
/// Setting and rotating are the same operation: the previous code is replaced with a new one.
/// </remarks>
public sealed class IssueNotebookAccessCodeCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookAccessRepository access,
    IAccessSecretService secrets,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<IssueNotebookAccessCodeCommand, Result<NotebookAccessCodeResponse>>
{
    public async Task<Result<NotebookAccessCodeResponse>> Handle(
        IssueNotebookAccessCodeCommand command,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var notebookAccess = await NotebookAccessResolver.RequireManageAsync(
            currentUser,
            users,
            notebooks,
            command.NotebookId,
            cancellationToken,
            lockForUpdate: true
        );
        if (!notebookAccess.IsSuccess)
        {
            return Result.Failure<NotebookAccessCodeResponse>(notebookAccess.Error!);
        }

        var notebook = notebookAccess.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookAccessCodeResponse>(NotebookErrors.InTrash);
        }

        if (notebook.Visibility != NotebookVisibility.Private)
        {
            return Result.Failure<NotebookAccessCodeResponse>(NotebookErrors.PublicAccessCodeNotAllowed);
        }

        var code = secrets.IssueCode();
        var protectedCode = secrets.Protect(notebook.Id, code);
        var nowUtc = timeProvider.GetUtcNow();
        var current = await access.FindAccessCodeAsync(notebook.Id, cancellationToken);

        if (current is null)
        {
            access.AddAccessCode(NotebookAccessCode.Issue(notebook.Id, protectedCode, nowUtc));
        }
        else
        {
            current.Rotate(protectedCode, nowUtc);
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

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new NotebookAccessCodeResponse(code.Reveal(), nowUtc));
    }
}
