using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.UpdateNotebook;

public sealed class UpdateNotebookCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<UpdateNotebookCommand, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(UpdateNotebookCommand command, CancellationToken cancellationToken)
    {
        var access = await NotebookAccessResolver.RequireWriteAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return Result.Failure<NotebookResponse>(access.Error!);
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.InTrash);
        }

        notebook.UpdateMetadata(
            NotebookInput.NormalizeTitle(command.Title),
            NotebookInput.NormalizeDescription(command.Description),
            timeProvider.GetUtcNow()
        );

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
