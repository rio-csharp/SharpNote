using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.ShareNotebook;

public sealed class ShareNotebookCommandHandler(
    INotebookAccessResolver accessResolver,
    IUserRepository users,
    INotebookShareRepository shares,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ShareNotebookCommand, Result<NotebookShareResponse>>
{
    public async Task<Result<NotebookShareResponse>> Handle(ShareNotebookCommand command, CancellationToken cancellationToken)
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
            return NotebookErrors.RecipientNotFound;
        }

        if (recipient.Id == notebook.OwnerId)
        {
            return NotebookErrors.ShareOwner;
        }

        var existing = await shares.FindAsync(notebook.Id, recipient.Id, cancellationToken);
        if (existing is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new NotebookShareResponse(notebook.Id, recipient.UserName, existing.GrantedAtUtc));
        }

        var share = NotebookShare.Create(notebook.Id, recipient.Id, timeProvider.GetUtcNow());
        shares.Add(share);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            unitOfWork.DiscardChanges();
            var concurrent = await shares.FindAsync(notebook.Id, recipient.Id, cancellationToken);
            if (concurrent is null)
            {
                return CommonErrors.ConcurrencyConflict;
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new NotebookShareResponse(notebook.Id, recipient.UserName, concurrent.GrantedAtUtc));
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success(new NotebookShareResponse(notebook.Id, recipient.UserName, share.GrantedAtUtc));
    }
}
