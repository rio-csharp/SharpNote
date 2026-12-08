using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.TrashNotebook;

public sealed class TrashNotebookCommandHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : ICommandHandler<TrashNotebookCommand, Result>
{
    public async Task<Result> Handle(TrashNotebookCommand command, CancellationToken cancellationToken)
    {
        var access = await NotebookAccessResolver.RequireManageAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken);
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

        return Result.Success();
    }
}
