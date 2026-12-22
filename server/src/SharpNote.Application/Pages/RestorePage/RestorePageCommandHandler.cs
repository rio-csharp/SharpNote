using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Pages.RestorePage;

public sealed class RestorePageCommandHandler(IPageAccessResolver accessResolver, IPageRepository pages, IUnitOfWork unitOfWork)
    : ICommandHandler<RestorePageCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(RestorePageCommand command, CancellationToken cancellationToken)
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
            // P-T97: Restoring an already active page succeeds without repositioning it.
            return Result.Success(PageResponse.From(page));
        }

        if (!page.IsTrashRoot)
        {
            return PageErrors.NotTrashRoot;
        }

        var group = await pages.ListByTrashedRootAsync(page.NotebookId, page.Id, cancellationToken);
        var rootSiblings = (await pages.ListActiveSiblingsAsync(page.NotebookId, null, cancellationToken)).ToList();
        var sortKey = SortKeys.KeyForInsert(rootSiblings, rootSiblings.Count);

        foreach (var member in group)
        {
            if (member.Id == page.Id)
            {
                member.RestoreRoot(sortKey);
            }
            else
            {
                member.RestoreMember();
            }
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

        return Result.Success(PageResponse.From(page));
    }
}
