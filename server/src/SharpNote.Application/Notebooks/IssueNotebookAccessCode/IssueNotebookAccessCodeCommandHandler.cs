using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.IssueNotebookAccessCode;

public sealed class IssueNotebookAccessCodeCommandHandler(
    INotebookAccessResolver accessResolver,
    INotebookAccessRepository access,
    IAccessCodeGenerator codeGenerator,
    IAccessCodeProtector protector,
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
        var notebookAccess = await accessResolver.RequireManageAsync(command.NotebookId, cancellationToken, lockForUpdate: true);
        if (!notebookAccess.IsSuccess)
        {
            return notebookAccess.Error;
        }

        var notebook = notebookAccess.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
        }

        if (!notebook.SupportsAccessCode)
        {
            return NotebookErrors.PublicAccessCodeNotAllowed;
        }

        var code = codeGenerator.Generate();
        var protectedCode = protector.Protect(notebook.Id, code);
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
            return CommonErrors.ConcurrencyConflict;
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new NotebookAccessCodeResponse(code.Reveal(), nowUtc));
    }
}
