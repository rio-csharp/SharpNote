using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;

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
        var grant = await accessResolver.RequireWritePageAsync(command.PageId, cancellationToken, lockForUpdate: true);
        if (!grant.IsSuccess)
        {
            return grant.Error;
        }

        var page = grant.Value!.Page;
        if (page.IsTrashed)
        {
            return Result.Success();
        }

        var activePages = await pages.ListActiveByNotebookAsync(page.NotebookId, cancellationToken);
        var trashedAtUtc = timeProvider.GetUtcNow();

        foreach (var member in PageHierarchy.CollectSubtree(page, activePages))
        {
            member.MoveToTrash(page.Id, trashedAtUtc);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
