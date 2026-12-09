using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.RevokeNotebookShare;

/// <remarks>
/// Revoking is idempotent, and a recipient nobody shared with is answered like a share that was never there,
/// so the endpoint cannot be used to probe which accounts exist.
/// </remarks>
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
        var access = await accessResolver.RequireManageAsync(command.NotebookId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
        }

        var identifier = AuthInput.NormalizeIdentifier(command.Recipient);
        var share = await shares.FindByIdentifierAsync(notebook.Id, identifier, cancellationToken);
        if (share is null && await RecipientAccounts.FindAsync(users, identifier, cancellationToken) is { } recipient)
        {
            share = await shares.FindAsync(notebook.Id, recipient.Id, cancellationToken);
        }

        if (share is null)
        {
            return Result.Success();
        }

        shares.Remove(share);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Success();
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }
}
