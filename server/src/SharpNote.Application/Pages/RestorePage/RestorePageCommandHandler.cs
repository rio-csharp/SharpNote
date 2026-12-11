using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;
using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Pages.RestorePage;

public sealed class RestorePageCommandHandler(
    IPageAccessResolver accessResolver,
    IPageRepository pages,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RestorePageCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(RestorePageCommand command, CancellationToken cancellationToken)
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
            return Result.Success(PageResponse.From(page));
        }

        if (!page.IsTrashRoot)
        {
            return PageErrors.NotTrashRoot;
        }

        var subtree = await pages.ListByTrashedRootAsync(page.NotebookId, page.Id, cancellationToken);
        var restoredAtUtc = timeProvider.GetUtcNow();

        var restoreToRoot = false;
        IReadOnlyList<Page>? activePages = null;
        if (page.ParentId is { } parentId)
        {
            activePages = await pages.ListActiveByNotebookAsync(page.NotebookId, cancellationToken);
            var activeById = activePages.ToDictionary(candidate => candidate.Id);
            if (!activeById.ContainsKey(parentId))
            {
                restoreToRoot = true;
            }
            else if (PageHierarchy.DepthOf(parentId, activeById) + PageHierarchy.SubtreeHeight(page.Id, subtree) > Page.MaxDepth)
            {
                return PageErrors.MaxDepthExceeded;
            }
        }

        var targetParentId = restoreToRoot ? null : page.ParentId;
        var targetSiblings = activePages is not null
            ? activePages.Where(candidate => candidate.ParentId == targetParentId).ToList()
            : await pages.ListActiveSiblingsAsync(page.NotebookId, targetParentId, cancellationToken);
        if (restoreToRoot)
        {
            page.RestoreToRoot(SortKeys.KeyForInsert(targetSiblings, targetSiblings.Count), restoredAtUtc);
        }
        else
        {
            var sortKey = page.SortKey;
            for (var index = 0; index < targetSiblings.Count; index++)
            {
                var comparison = string.CompareOrdinal(targetSiblings[index].SortKey, sortKey);
                if (comparison < 0)
                {
                    continue;
                }

                if (comparison == 0)
                {
                    sortKey = SortKeys.KeyForInsert(targetSiblings, index);
                }

                break;
            }

            page.Restore(sortKey, restoredAtUtc);
        }

        foreach (var member in subtree)
        {
            if (member.Id != page.Id)
            {
                member.Restore(restoredAtUtc);
            }
        }

        var saveResult = await unitOfWork.TrySaveAsync(cancellationToken);
        if (!saveResult.IsSuccess)
        {
            return saveResult.Error;
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(PageResponse.From(page));
    }
}
