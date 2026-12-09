using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.RenameNotebook;

public sealed class RenameNotebookCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RenameNotebookCommand, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(RenameNotebookCommand command, CancellationToken cancellationToken)
    {
        var access = await NotebookAccessResolver.RequireManageAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return Result.Failure<NotebookResponse>(access.Error!);
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.InTrash);
        }

        var slug = NotebookInput.NormalizeSlug(command.Slug);
        if (slug == notebook.Slug)
        {
            return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
        }

        if (await notebooks.SlugExistsAsync(notebook.OwnerId, slug, cancellationToken))
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.SlugTaken);
        }

        notebook.ChangeSlug(slug, timeProvider.GetUtcNow());

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.SlugTaken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure<NotebookResponse>(CommonErrors.ConcurrencyConflict);
        }

        return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
