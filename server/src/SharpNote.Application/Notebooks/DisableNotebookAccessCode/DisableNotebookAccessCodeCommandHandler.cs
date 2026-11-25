using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.DisableNotebookAccessCode;

/// <remarks>
/// Removing the code row cascades to its grants, so outstanding access ends with the code. The delete is
/// one statement, which makes a repeated or concurrent disable succeed instead of conflicting.
/// </remarks>
public sealed class DisableNotebookAccessCodeCommandHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, INotebookAccessRepository access)
    : ICommandHandler<DisableNotebookAccessCodeCommand, Result>
{
    public async Task<Result> Handle(DisableNotebookAccessCodeCommand command, CancellationToken cancellationToken)
    {
        var notebookAccess = await NotebookAccessResolver.RequireManageAsync(currentUser, users, notebooks, command.NotebookId, cancellationToken);
        if (!notebookAccess.IsSuccess)
        {
            return Result.Failure(notebookAccess.Error!);
        }

        var notebook = notebookAccess.Value!.Notebook;
        if (notebook.IsTrashed)
        {
            return Result.Failure(NotebookErrors.InTrash);
        }

        await access.DeleteAccessCodeAsync(notebook.Id, cancellationToken);

        return Result.Success();
    }
}
