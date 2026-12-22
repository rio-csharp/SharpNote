using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.UpdateNotebook;

public sealed class UpdateNotebookCommandHandler(
    INotebookAccessResolver accessResolver,
    INotebookRepository notebooks,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<UpdateNotebookCommand, Result<NotebookResponse>>
{
    private const string TitleIndexName = "IX_Notebooks_OwnerId_LowerTitle";

    public async Task<Result<NotebookResponse>> Handle(UpdateNotebookCommand command, CancellationToken cancellationToken)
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

        var title = NotebookInput.NormalizeTitle(command.Title);
        if (!string.Equals(title, notebook.Title, StringComparison.OrdinalIgnoreCase))
        {
            var conflict = await notebooks.FindByTitleAsync(notebook.OwnerId, title, cancellationToken);
            if (conflict is not null && conflict.Id != notebook.Id)
            {
                return conflict.IsTrashed ? NotebookErrors.TitleTakenInTrash : NotebookErrors.TitleTaken;
            }
        }

        notebook.UpdateMetadata(
            title,
            NotebookInput.NormalizeDescription(command.Description),
            NotebookInput.NormalizeIcon(command.Icon),
            timeProvider.GetUtcNow()
        );

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException exception)
        {
            unitOfWork.DiscardChanges();
            if (exception.ConstraintName == TitleIndexName)
            {
                var conflict = await notebooks.FindByTitleAsync(notebook.OwnerId, title, cancellationToken);
                return conflict?.IsTrashed == true ? NotebookErrors.TitleTakenInTrash : NotebookErrors.TitleTaken;
            }

            if (
                exception.ConstraintName is null
                && await notebooks.FindByTitleAsync(notebook.OwnerId, title, cancellationToken) is { } titleConflict
                && titleConflict.Id != notebook.Id
            )
            {
                return titleConflict.IsTrashed ? NotebookErrors.TitleTakenInTrash : NotebookErrors.TitleTaken;
            }

            return CommonErrors.ConcurrencyConflict;
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
