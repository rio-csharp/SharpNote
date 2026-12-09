using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.MovePage;

public sealed class MovePageCommandHandler(
    IPageAccessResolver accessResolver,
    IPageRepository pages,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<MovePageCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(MovePageCommand command, CancellationToken cancellationToken)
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
            return PageErrors.InTrash;
        }

        if (command.ParentId == page.Id)
        {
            return PageErrors.CycleDetected;
        }

        if (command.ParentId is { } targetParentId)
        {
            var activePages = await pages.ListActiveByNotebookAsync(page.NotebookId, cancellationToken);
            var byId = activePages.ToDictionary(candidate => candidate.Id);
            if (!byId.ContainsKey(targetParentId))
            {
                return PageErrors.ParentNotFound;
            }

            if (PageHierarchy.IsDescendant(page.Id, targetParentId, byId))
            {
                return PageErrors.CycleDetected;
            }

            var targetParentDepth = PageHierarchy.DepthOf(targetParentId, byId);
            var movingSubtreeHeight = PageHierarchy.SubtreeHeight(page.Id, activePages);
            if (targetParentDepth + movingSubtreeHeight > Page.MaxDepth)
            {
                return PageErrors.MaxDepthExceeded;
            }
        }

        var siblings = (await pages.ListActiveSiblingsAsync(page.NotebookId, command.ParentId, cancellationToken))
            .Where(candidate => candidate.Id != page.Id)
            .ToList();

        var insertIndex = 0;
        if (command.AfterPageId is { } afterPageId)
        {
            var foundIndex = siblings.FindIndex(candidate => candidate.Id == afterPageId);
            if (foundIndex < 0)
            {
                return PageErrors.AfterPageNotFound;
            }

            insertIndex = foundIndex + 1;
        }

        var sortKey = PageSortKeys.KeyForInsert(siblings, insertIndex);
        page.MoveTo(command.ParentId, sortKey, timeProvider.GetUtcNow());

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(PageResponse.From(page));
    }
}
