using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.RestorePage;

public sealed class RestorePageCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IPageRepository pages,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RestorePageCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(RestorePageCommand command, CancellationToken cancellationToken)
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
            return Result.Failure<PageResponse>(grant.Error!);
        }

        var page = grant.Value!.Page;
        if (!page.IsTrashed)
        {
            return Result.Success(PageResponse.From(page));
        }

        if (!page.IsTrashRoot)
        {
            return Result.Failure<PageResponse>(PageErrors.NotTrashRoot);
        }

        var subtree = await pages.ListByTrashedRootAsync(page.NotebookId, page.Id, cancellationToken);
        var restoredAtUtc = timeProvider.GetUtcNow();

        var restoreToRoot = false;
        if (page.ParentId is { } parentId)
        {
            var activePages = await pages.ListActiveByNotebookAsync(page.NotebookId, cancellationToken);
            var activeById = activePages.ToDictionary(candidate => candidate.Id);
            if (!activeById.ContainsKey(parentId))
            {
                restoreToRoot = true;
            }
            else if (PageHierarchy.DepthOf(parentId, activeById) + PageHierarchy.SubtreeHeight(page.Id, subtree) > Page.MaxDepth)
            {
                return Result.Failure<PageResponse>(PageErrors.MaxDepthExceeded);
            }
        }

        var targetParentId = restoreToRoot ? null : page.ParentId;
        var targetSiblings = await pages.ListActiveSiblingsAsync(page.NotebookId, targetParentId, cancellationToken);
        var sortKey = PageSortKeys.KeyForInsert(targetSiblings, targetSiblings.Count);

        if (restoreToRoot)
        {
            page.RestoreToRoot(sortKey, restoredAtUtc);
        }
        else
        {
            page.Restore(sortKey, restoredAtUtc);
        }

        foreach (var member in subtree)
        {
            if (member.Id != page.Id)
            {
                member.Restore(restoredAtUtc);
            }
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure<PageResponse>(CommonErrors.ConcurrencyConflict);
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(PageResponse.From(page));
    }
}
