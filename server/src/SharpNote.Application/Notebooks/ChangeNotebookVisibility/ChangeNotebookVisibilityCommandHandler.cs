using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.ChangeNotebookVisibility;

public sealed class ChangeNotebookVisibilityCommandHandler(
    INotebookAccessResolver accessResolver,
    INotebookAccessRepository accessRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ChangeNotebookVisibilityCommand, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(ChangeNotebookVisibilityCommand command, CancellationToken cancellationToken)
    {
        if (!NotebookVisibilityNames.TryParse(command.Visibility, out var visibility))
        {
            return NotebookErrors.InvalidVisibility;
        }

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

        notebook.ChangeVisibility(visibility, timeProvider.GetUtcNow());

        if (!notebook.SupportsAccessCode)
        {
            await accessRepository.DeleteAccessCodeAsync(notebook.Id, cancellationToken);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
