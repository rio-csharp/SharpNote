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

        var access = await accessResolver.RequireWritePageAsync(command.PageId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var page = access.Value!.Page;
        if (!page.IsTrashed)
        {
            return PageErrors.NotInTrash;
        }

        if (!page.IsTrashRoot)
        {
            return PageErrors.NotTrashRoot;
        }

        // Compare exact UTC instants (PostgreSQL stores microseconds).
        if (page.TrashedAtUtc!.Value.UtcDateTime != command.ExpectedTrashedAtUtc.UtcDateTime)
        {
            return PageErrors.TrashEntryChanged;
        }

        var group = await pages.ListByTrashedRootAsync(page.NotebookId, page.Id, cancellationToken);
        pages.RemoveRange(group);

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
