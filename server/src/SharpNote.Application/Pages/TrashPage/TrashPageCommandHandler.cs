using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.TrashPage;

public sealed class TrashPageCommandHandler(
    IPageAccessResolver accessResolver,
    IPageRepository pages,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<TrashPageCommand, Result>
{
    public async Task<Result> Handle(TrashPageCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var access = await accessResolver.RequireWritePageAsync(command.PageId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var page = access.Value!.Page;
        if (page.IsTrashed)
        {
            return Result.Success();
        }

        IReadOnlyList<Domain.Pages.Page> subtree;
        try
        {
            subtree = await pages.ListActiveSubtreeAsync(page.NotebookId, page.Id, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return PageErrors.HierarchyCorrupt;
        }

        var now = timeProvider.GetUtcNow();
        foreach (var member in subtree)
        {
            member.MoveToTrash(page.Id, now);
        }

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
