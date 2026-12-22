using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Pages.MovePage;

public sealed class MovePageCommandHandler(IPageAccessResolver accessResolver, IPageRepository pages, IUnitOfWork unitOfWork)
    : ICommandHandler<MovePageCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(MovePageCommand command, CancellationToken cancellationToken)
    {
        if (command.ParentId == Guid.Empty)
        {
            return PageErrors.ParentNotFound;
        }

        if (command.AfterPageId == Guid.Empty)
        {
            return PageErrors.AfterPageNotFound;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var access = await accessResolver.RequireWritePageAsync(command.PageId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var page = access.Value!.Page;
        if (page.IsTrashed)
        {
            return PageErrors.InTrash;
        }

        if (command.ParentId == page.Id)
        {
            return PageErrors.CycleDetected;
        }

        if (command.AfterPageId == page.Id)
        {
            return PageErrors.AfterPageNotFound;
        }

        var notebookId = page.NotebookId;
        var parentChanged = command.ParentId != page.ParentId;

        // P-T42: Skip ancestor/subtree-height queries when reordering under the same parent or moving to root.
        if (parentChanged && command.ParentId is { } targetParentId)
        {
            IReadOnlyList<Guid> ancestorChain;
            int movingHeight;
            try
            {
                ancestorChain = await pages.GetAncestorChainAsync(notebookId, targetParentId, cancellationToken);
                if (ancestorChain.Count == 0)
                {
                    return PageErrors.ParentNotFound;
                }

                if (ancestorChain.Contains(page.Id))
                {
                    return PageErrors.CycleDetected;
                }

                movingHeight = await pages.GetSubtreeHeightAsync(notebookId, page.Id, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                return PageErrors.HierarchyCorrupt;
            }

            if (ancestorChain.Count + movingHeight > Page.MaxDepth)
            {
                return PageErrors.MaxDepthExceeded;
            }
        }

        var allDestinationSiblings = (await pages.ListActiveSiblingsAsync(notebookId, command.ParentId, cancellationToken)).ToList();
        var otherSiblings = allDestinationSiblings.Where(sibling => sibling.Id != page.Id).ToList();

        var insertIndex = 0;
        if (command.AfterPageId is { } afterPageId)
        {
            var afterIndex = otherSiblings.FindIndex(sibling => sibling.Id == afterPageId);
            if (afterIndex < 0)
            {
                return PageErrors.AfterPageNotFound;
            }

            insertIndex = afterIndex + 1;
        }

        // P-T30: No-op if parent and logical immediate predecessor are unchanged.
        if (!parentChanged)
        {
            var currentIndex = allDestinationSiblings.FindIndex(sibling => sibling.Id == page.Id);
            var currentAfterId = currentIndex > 0 ? allDestinationSiblings[currentIndex - 1].Id : (Guid?)null;
            if (currentAfterId == command.AfterPageId)
            {
                return Result.Success(PageResponse.From(page));
            }
        }

        var sortKey = SortKeys.KeyForInsert(otherSiblings, insertIndex);
        page.MoveTo(command.ParentId, sortKey);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            unitOfWork.DiscardChanges();
            return CommonErrors.ConcurrencyConflict;
        }

        return Result.Success(PageResponse.From(page));
    }
}
