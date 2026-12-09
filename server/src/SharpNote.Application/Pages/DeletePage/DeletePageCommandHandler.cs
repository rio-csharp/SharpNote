using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.DeletePage;

public sealed class DeletePageCommandHandler(IPageAccessResolver accessResolver, IPageRepository pages, IUnitOfWork unitOfWork)
    : ICommandHandler<DeletePageCommand, Result>
{
    public async Task<Result> Handle(DeletePageCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var grant = await accessResolver.RequireWritePageAsync(command.PageId, cancellationToken, lockForUpdate: true);
        if (!grant.IsSuccess)
        {
            return grant.Error;
        }

        var page = grant.Value!.Page;
        if (!page.IsTrashed)
        {
            return PageErrors.NotInTrash;
        }

        if (!page.IsTrashRoot)
        {
            return PageErrors.NotTrashRoot;
        }

        var subtree = await pages.ListByTrashedRootAsync(page.NotebookId, page.Id, cancellationToken);
        if (subtree.Count == 0)
        {
            return CommonErrors.ConcurrencyConflict;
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
                : CommonErrors.ConcurrencyConflict;
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
