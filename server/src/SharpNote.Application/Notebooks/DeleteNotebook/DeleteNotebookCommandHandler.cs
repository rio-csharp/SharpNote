using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.DeleteNotebook;

public sealed class DeleteNotebookCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IUnitOfWork unitOfWork
) : ICommandHandler<DeleteNotebookCommand, Result>
{
    public async Task<Result> Handle(DeleteNotebookCommand command, CancellationToken cancellationToken)
    {
        var access = await NotebookAccessResolver.RequireOwnerAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return Result.Failure(access.Error!);
        }

        var notebook = access.Value!.Notebook;

        // Permanent deletion is only reachable through the trash, so an active notebook is never destroyed in one step.
        if (!notebook.IsTrashed)
        {
            return Result.Failure(NotebookErrors.NotInTrash);
        }

        notebooks.Remove(notebook);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            // Another request deleted the same row between the lookup and the delete, which is the same end state.
            return Result.Success();
        }

        return Result.Success();
    }
}
