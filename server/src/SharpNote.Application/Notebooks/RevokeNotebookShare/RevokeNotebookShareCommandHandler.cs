using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.RevokeNotebookShare;

public sealed class RevokeNotebookShareCommandHandler(
    INotebookAccessResolver accessResolver,
    IUserRepository users,
    INotebookShareRepository shares,
    IUnitOfWork unitOfWork
) : ICommandHandler<RevokeNotebookShareCommand, Result>
{
    public async Task<Result> Handle(RevokeNotebookShareCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var access = await accessResolver.RequireOwnerAsync(command.NotebookId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
        }

        var userName = AuthInput.NormalizeIdentifier(command.Recipient);
        var recipient = await users.FindByUserNameAsync(userName, cancellationToken);
        if (recipient is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }

        var share = await shares.FindAsync(notebook.Id, recipient.Id, cancellationToken);
        if (share is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }

        shares.Remove(share);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        return Result.Success();
    }
}
