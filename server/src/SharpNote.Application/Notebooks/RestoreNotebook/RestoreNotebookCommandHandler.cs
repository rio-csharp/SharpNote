using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.RestoreNotebook;

public sealed class RestoreNotebookCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RestoreNotebookCommand, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(RestoreNotebookCommand command, CancellationToken cancellationToken)
    {
        var access = await NotebookAccessResolver.RequireOwnerAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return Result.Failure<NotebookResponse>(access.Error!);
        }

        var notebook = access.Value!.Notebook;

        // Restoring an active notebook is a no-op, which keeps the endpoint idempotent.
        notebook.Restore(timeProvider.GetUtcNow());

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure<NotebookResponse>(CommonErrors.ConcurrencyConflict);
        }

        return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
