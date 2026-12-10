using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.TrashNotebook;

public sealed class TrashNotebookCommandHandler(
    INotebookAccessResolver accessResolver,
    INotebookShareRepository shares,
    INotebookAccessRepository accessRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<TrashNotebookCommand, Result>
{
    public async Task<Result> Handle(TrashNotebookCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var access = await accessResolver.RequireOwnerAsync(command.NotebookId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        access.Value!.Notebook.MoveToTrash(timeProvider.GetUtcNow());

        var saveResult = await unitOfWork.TrySaveAsync(cancellationToken);
        if (!saveResult.IsSuccess)
        {
            return saveResult.Error;
        }

        await shares.DeleteAllForNotebookAsync(command.NotebookId, cancellationToken);
        await accessRepository.DeleteAccessCodeAsync(command.NotebookId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
