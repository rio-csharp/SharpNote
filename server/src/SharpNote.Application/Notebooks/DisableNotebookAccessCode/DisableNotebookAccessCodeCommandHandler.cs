using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.DisableNotebookAccessCode;

public sealed class DisableNotebookAccessCodeCommandHandler(INotebookAccessResolver accessResolver, INotebookAccessRepository access)
    : ICommandHandler<DisableNotebookAccessCodeCommand, Result>
{
    public async Task<Result> Handle(DisableNotebookAccessCodeCommand command, CancellationToken cancellationToken)
    {
        var notebookAccess = await accessResolver.RequireManageAsync(command.NotebookId, cancellationToken);
        if (!notebookAccess.IsSuccess)
        {
            return notebookAccess.Error;
        }

        var notebook = notebookAccess.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return NotebookErrors.InTrash;
        }

        await access.DeleteAccessCodeAsync(notebook.Id, cancellationToken);

        return Result.Success();
    }
}
