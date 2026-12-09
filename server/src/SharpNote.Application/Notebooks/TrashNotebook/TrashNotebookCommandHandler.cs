using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.TrashNotebook;

public sealed class TrashNotebookCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookShareRepository shares,
    INotebookAccessRepository accessCodes,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<TrashNotebookCommand, Result>
{
    public async Task<Result> Handle(TrashNotebookCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var access = await NotebookAccessResolver.RequireOwnerAsync(
            currentUser,
            users,
            notebooks,
            command.NotebookId,
            cancellationToken,
            lockForUpdate: true
        );
        if (!access.IsSuccess)
        {
            return Result.Failure(access.Error!);
        }

        // Idempotent: trashing a notebook that is already in the trash still ends in a successful trash.
        access.Value!.Notebook.MoveToTrash(timeProvider.GetUtcNow());

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        await shares.DeleteAllForNotebookAsync(command.NotebookId, cancellationToken);
        await accessCodes.DeleteAccessCodeAsync(command.NotebookId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
