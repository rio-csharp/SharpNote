using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.UpdateNotebook;

public sealed class UpdateNotebookCommandHandler(INotebookAccessResolver accessResolver, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : ICommandHandler<UpdateNotebookCommand, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(UpdateNotebookCommand command, CancellationToken cancellationToken)
    {
        var access = await accessResolver.RequireWriteAsync(command.NotebookId, cancellationToken);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebook = access.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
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
            return CommonErrors.ConcurrencyConflict;
        }

        return Result.Success(NotebookResponse.From(notebook, access.Value.OwnerUserName, access.Value.OwnerDisplayName));
    }
}
