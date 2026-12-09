using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.AcceptNotebookInvitation;

public sealed class AcceptNotebookInvitationCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookShareRepository shares,
    IUnitOfWork unitOfWork
) : ICommandHandler<AcceptNotebookInvitationCommand, Result>
{
    public async Task<Result> Handle(AcceptNotebookInvitationCommand command, CancellationToken cancellationToken)
    {
        var recipient = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
        if (!recipient.IsSuccess)
        {
            return Result.Failure(recipient.Error!);
        }

        var user = recipient.Value!;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var notebook = await notebooks.FindForUpdateAsync(command.NotebookId, cancellationToken);
        if (notebook is null || notebook.IsTrashed || notebook.OwnerId == user.Id)
        {
            return Result.Failure(NotebookErrors.NotFound);
        }

        var invitation = await shares.FindByIdAsync(notebook.Id, command.InvitationId, cancellationToken);
        if (invitation?.RecipientId == user.Id)
        {
            return Result.Success();
        }

        if (
            invitation is not { IsPending: true }
            || !NotebookInvitationRecipient.Identifiers(user).Contains(invitation.RecipientIdentifier, StringComparer.Ordinal)
        )
        {
            return Result.Failure(NotebookErrors.NotFound);
        }

        var existing = await shares.FindAsync(notebook.Id, user.Id, cancellationToken);
        if (existing is null)
        {
            invitation.Claim(user.Id);
        }
        else
        {
            if (invitation.Role > existing.Role)
            {
                existing.ChangeRole(invitation.Role);
            }

            shares.Remove(invitation);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }
}
