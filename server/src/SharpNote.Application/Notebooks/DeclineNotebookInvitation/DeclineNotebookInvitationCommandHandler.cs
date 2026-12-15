using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.DeclineNotebookInvitation;

public sealed class DeclineNotebookInvitationCommandHandler(
    ICurrentUserService currentUser,
    INotebookRepository notebooks,
    INotebookShareRepository shares,
    IUnitOfWork unitOfWork
) : ICommandHandler<DeclineNotebookInvitationCommand, Result>
{
    public async Task<Result> Handle(DeclineNotebookInvitationCommand command, CancellationToken cancellationToken)
    {
        var recipient = await currentUser.RequireAsync(cancellationToken);
        if (!recipient.IsSuccess)
        {
            return recipient.Error;
        }

        var user = recipient.Value!;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var notebook = await notebooks.FindForUpdateAsync(command.NotebookId, cancellationToken);
        if (notebook is null || notebook.IsTrashed || notebook.OwnerId == user.Id)
        {
            return NotebookErrors.NotFound;
        }

        var invitation = await shares.FindByIdAsync(notebook.Id, command.InvitationId, cancellationToken);
        if (
            invitation is not { IsPending: true }
            || !NotebookInvitationRecipient.Identifiers(user).Contains(invitation.RecipientIdentifier, StringComparer.Ordinal)
        )
        {
            return NotebookErrors.NotFound;
        }

        shares.Remove(invitation);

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
