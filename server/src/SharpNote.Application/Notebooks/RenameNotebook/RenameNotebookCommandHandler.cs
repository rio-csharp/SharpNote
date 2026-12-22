using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.RenameNotebook;

public sealed class RenameNotebookCommandHandler(
    INotebookAccessResolver accessResolver,
    INotebookRepository notebooks,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RenameNotebookCommand, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(RenameNotebookCommand command, CancellationToken cancellationToken)
    {
        var access = await accessResolver.RequireOwnerAsync(command.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
        }

        var slug = NotebookInput.NormalizeSlug(command.Slug);
        if (slug == notebook.Slug)
        {
            return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
        }

        if (await notebooks.FindBySlugAsync(notebook.OwnerId, slug, cancellationToken) is { } conflict && conflict.Id != notebook.Id)
        {
            return conflict.IsTrashed ? NotebookErrors.SlugTakenInTrash : NotebookErrors.SlugTaken;
        }

        notebook.ChangeSlug(slug, timeProvider.GetUtcNow());

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            unitOfWork.DiscardChanges();
            var existing = await notebooks.FindBySlugAsync(notebook.OwnerId, slug, cancellationToken);
            return existing?.IsTrashed == true ? NotebookErrors.SlugTakenInTrash : NotebookErrors.SlugTaken;
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
