using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.ChangeNotebookVisibility;

public sealed class ChangeNotebookVisibilityCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookAccessRepository accessCodes,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ChangeNotebookVisibilityCommand, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(ChangeNotebookVisibilityCommand command, CancellationToken cancellationToken)
    {
        if (!NotebookVisibilityNames.TryParse(command.Visibility, out var visibility))
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.InvalidVisibility);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var access = await NotebookAccessResolver.RequireManageAsync(
            currentUser,
            users,
            notebooks,
            command.NotebookId,
            cancellationToken,
            lockForUpdate: true
        );
        if (!access.IsSuccess)
        {
            return Result.Failure<NotebookResponse>(access.Error!);
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.InTrash);
        }

        notebook.ChangeVisibility(visibility, timeProvider.GetUtcNow());

        if (visibility == NotebookVisibility.Public)
        {
            await accessCodes.DeleteAccessCodeAsync(notebook.Id, cancellationToken);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure<NotebookResponse>(CommonErrors.ConcurrencyConflict);
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
