using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;

namespace SharpNote.Application.Pages.DeletePage;

public sealed class DeletePageCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IPageRepository pages,
    IUnitOfWork unitOfWork
) : ICommandHandler<DeletePageCommand, Result>
{
    public async Task<Result> Handle(DeletePageCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var grant = await PageAccessResolver.RequireWritePageAsync(
            currentUser,
            users,
            notebooks,
            pages,
            command.PageId,
            cancellationToken,
            lockForUpdate: true
        );
        if (!grant.IsSuccess)
        {
            return Result.Failure(grant.Error!);
        }

        var page = grant.Value!.Page;
        if (!page.IsTrashed)
        {
            return Result.Failure(PageErrors.NotInTrash);
        }

        if (!page.IsTrashRoot)
        {
            return Result.Failure(PageErrors.NotTrashRoot);
        }

        var subtree = await pages.ListByTrashedRootAsync(page.NotebookId, page.Id, cancellationToken);
        if (subtree.Count == 0)
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        pages.RemoveRange(subtree);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return await pages.FindNotebookIdAsync(command.PageId, cancellationToken) is null
                ? Result.Success()
                : Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
