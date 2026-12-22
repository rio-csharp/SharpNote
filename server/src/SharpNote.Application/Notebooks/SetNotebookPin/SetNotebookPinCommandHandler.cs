using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.SetNotebookPin;

public sealed class SetNotebookPinCommandHandler(INotebookAccessResolver accessResolver, IUnitOfWork unitOfWork)
    : ICommandHandler<SetNotebookPinCommand, Result>
{
    public async Task<Result> Handle(SetNotebookPinCommand command, CancellationToken cancellationToken)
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

        if (notebook.IsPinned == command.IsPinned)
        {
            return Result.Success();
        }

        notebook.SetPinned(command.IsPinned);

        var saveResult = await unitOfWork.TrySaveAsync(cancellationToken);
        return saveResult.IsSuccess ? Result.Success() : saveResult.Error;
    }
}
