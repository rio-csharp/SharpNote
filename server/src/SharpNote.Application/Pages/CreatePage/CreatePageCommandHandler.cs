using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Pages.CreatePage;

public sealed class CreatePageCommandHandler(
    IPageAccessResolver accessResolver,
    IPageRepository pages,
    IPageReadStore pageReadStore,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<CreatePageCommand, Result<PageResponse>>
{
    private const int MaxGeneratedSlugAttempts = 5;
    private const string SlugIndexName = "IX_Pages_NotebookId_Slug";

    public async Task<Result<PageResponse>> Handle(CreatePageCommand command, CancellationToken cancellationToken)
    {
        if (command.ParentId == Guid.Empty)
        {
            return PageErrors.ParentNotFound;
        }

        if (command.AfterPageId == Guid.Empty)
        {
            return PageErrors.AfterPageNotFound;
        }

        var hasCustomSlug = !string.IsNullOrWhiteSpace(command.Slug);
        var title = Page.NormalizeTitle(command.Title);
        var icon = EmojiIcon.Normalize(command.Icon);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var access = await accessResolver.RequireWriteNotebookAsync(command.NotebookId, cancellationToken, lockForUpdate: true);
        if (!access.IsSuccess)
        {
            return access.Error;
        }

        var notebookId = access.Value!.Notebook.Id;
        if (command.ParentId is { } parentId)
        {
            IReadOnlyList<Guid> ancestorChain;
            try
            {
                ancestorChain = await pages.GetAncestorChainAsync(notebookId, parentId, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                return PageErrors.HierarchyCorrupt;
            }

            if (ancestorChain.Count == 0)
            {
                return PageErrors.ParentNotFound;
            }

            if (ancestorChain.Count >= Page.MaxDepth)
            {
                return PageErrors.MaxDepthExceeded;
            }
        }

        var initialSortKey = await ResolveSortKeyAsync(notebookId, command.ParentId, command.AfterPageId, cancellationToken);
        if (!initialSortKey.IsSuccess)
        {
            return initialSortKey.Error;
        }

        var now = timeProvider.GetUtcNow();
        var sortKey = initialSortKey.Value!;

        if (hasCustomSlug)
        {
            var customSlug = PageSlug.Normalize(command.Slug);
            var existing = await pageReadStore.FindBySlugAsync(notebookId, customSlug, cancellationToken);
            if (existing is not null)
            {
                return existing.IsTrashed ? PageErrors.SlugTakenInTrash : PageErrors.SlugTaken;
            }

            return (
                await TryCreatePageAsync(
                    notebookId,
                    command.ParentId,
                    title,
                    icon,
                    customSlug,
                    sortKey,
                    now,
                    transaction,
                    cancellationToken,
                    retryOnSlugConflict: false,
                    resolveTrashedSlugConflict: true
                )
            )!;
        }

        var baseSlug = PageSlug.GenerateFromTitle(title);
        var candidateSlug = baseSlug;

        for (var attempt = 0; attempt < MaxGeneratedSlugAttempts; attempt++)
        {
            if (attempt > 0)
            {
                var retrySortKey = await ResolveSortKeyAsync(notebookId, command.ParentId, command.AfterPageId, cancellationToken);
                if (!retrySortKey.IsSuccess)
                {
                    return retrySortKey.Error;
                }

                sortKey = retrySortKey.Value!;
                candidateSlug = PageSlug.AppendRandomSuffix(baseSlug);
            }
            else if (await pages.SlugExistsAsync(notebookId, candidateSlug, cancellationToken))
            {
                candidateSlug = PageSlug.AppendRandomSuffix(baseSlug);
            }

            var result = await TryCreatePageAsync(
                notebookId,
                command.ParentId,
                title,
                icon,
                candidateSlug,
                sortKey,
                now,
                transaction,
                cancellationToken,
                retryOnSlugConflict: attempt < MaxGeneratedSlugAttempts - 1,
                resolveTrashedSlugConflict: false
            );

            if (result is not null)
            {
                return result;
            }
        }

        return PageErrors.SlugTaken;
    }

    private async Task<Result<PageResponse>?> TryCreatePageAsync(
        Guid notebookId,
        Guid? parentId,
        string title,
        string? icon,
        string slug,
        string sortKey,
        DateTimeOffset now,
        ITransaction transaction,
        CancellationToken cancellationToken,
        bool retryOnSlugConflict,
        bool resolveTrashedSlugConflict
    )
    {
        var page = Page.Create(notebookId, parentId, title, icon, slug, sortKey, now);
        pages.Add(page);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(PageResponse.From(page));
        }
        catch (UniqueConstraintViolationException exception)
            when (exception.ConstraintName is null || exception.ConstraintName == SlugIndexName)
        {
            unitOfWork.DiscardChanges();
            if (retryOnSlugConflict)
            {
                return null;
            }

            return resolveTrashedSlugConflict ? await ResolveSlugConflictAsync(notebookId, slug, cancellationToken) : PageErrors.SlugTaken;
        }
        catch (UniqueConstraintViolationException)
        {
            unitOfWork.DiscardChanges();
            return CommonErrors.ConcurrencyConflict;
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }
    }

    private async Task<Result<string>> ResolveSortKeyAsync(
        Guid notebookId,
        Guid? parentId,
        Guid? afterPageId,
        CancellationToken cancellationToken
    )
    {
        var siblings = (await pages.ListActiveSiblingsAsync(notebookId, parentId, cancellationToken)).ToList();
        var insertIndex = siblings.Count;
        if (afterPageId is { } targetAfterId)
        {
            var afterIndex = siblings.FindIndex(sibling => sibling.Id == targetAfterId);
            if (afterIndex < 0)
            {
                return PageErrors.AfterPageNotFound;
            }

            insertIndex = afterIndex + 1;
        }

        return Result.Success(SortKeys.KeyForInsert(siblings, insertIndex));
    }

    private async Task<Error> ResolveSlugConflictAsync(Guid notebookId, string slug, CancellationToken cancellationToken)
    {
        var conflict = await pageReadStore.FindBySlugAsync(notebookId, slug, cancellationToken);
        return conflict?.IsTrashed == true ? PageErrors.SlugTakenInTrash : PageErrors.SlugTaken;
    }
}
