using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.LeaveSharedNotebook;

public sealed class LeaveSharedNotebookCommandHandler(
    ICurrentUserService currentUser,
    INotebookRepository notebooks,
    INotebookShareRepository shares,
    IUnitOfWork unitOfWork
) : ICommandHandler<LeaveSharedNotebookCommand, Result>
{
    public async Task<Result> Handle(LeaveSharedNotebookCommand command, CancellationToken cancellationToken)
    {
        var member = await currentUser.RequireAsync(cancellationToken);
        if (!member.IsSuccess)
        {
            return member.Error;
        }

        var user = member.Value!;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var notebook = await notebooks.FindForUpdateAsync(command.NotebookId, cancellationToken);
        if (notebook is null || notebook.IsTrashed || notebook.OwnerId == user.Id)
        {
            return NotebookErrors.NotFound;
        }

        var share = await shares.FindAsync(notebook.Id, user.Id, cancellationToken);
        if (share is null)
        {
            return NotebookErrors.NotFound;
        }

        shares.Remove(share);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        return Result.Success();
    }
}
