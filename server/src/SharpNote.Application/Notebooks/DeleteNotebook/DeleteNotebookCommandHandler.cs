using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.DeleteNotebook;

public sealed class DeleteNotebookCommandHandler(
    INotebookAccessResolver accessResolver,
    INotebookRepository notebooks,
    IMediaAssetRepository mediaAssets,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<DeleteNotebookCommand, Result>
{
    public async Task<Result> Handle(DeleteNotebookCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var access = await accessResolver.RequireOwnerAsync(command.NotebookId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebook = access.Value!.Notebook;
        if (!notebook.IsTrashed)
        {
            return NotebookErrors.NotInTrash;
        }

        var notebookAssets = await mediaAssets.ListByNotebookAsync(notebook.Id, cancellationToken);
        if (notebookAssets.Count > 0)
        {
            mediaAssets.EnqueueStorageDeletions(notebookAssets.Select(asset => asset.StorageKey), timeProvider.GetUtcNow());
            mediaAssets.RemoveRange(notebookAssets);
        }

        notebooks.Remove(notebook);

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
