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

namespace SharpNote.Application.Pages.CreatePage;

public sealed class CreatePageCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IPageRepository pages,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<CreatePageCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(CreatePageCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var grant = await PageAccessResolver.RequireWriteNotebookAsync(
            currentUser,
            users,
            notebooks,
            command.NotebookId,
            cancellationToken,
            lockForUpdate: true
        );
        if (!grant.IsSuccess)
        {
            return Result.Failure<PageResponse>(grant.Error!);
        }

        var kind = PageKind.Document;
        if (command.Kind is not null && !PageKindNames.TryParse(command.Kind, out kind))
        {
            return Result.Failure<PageResponse>(PageErrors.InvalidKind);
        }

        if (command.ParentId is { } parentId)
        {
            var activePages = await pages.ListActiveByNotebookAsync(command.NotebookId, cancellationToken);
            var byId = activePages.ToDictionary(candidate => candidate.Id);
            if (!byId.ContainsKey(parentId))
            {
                return Result.Failure<PageResponse>(PageErrors.ParentNotFound);
            }

            if (PageHierarchy.DepthOf(parentId, byId) + 1 > Page.MaxDepth)
            {
                return Result.Failure<PageResponse>(PageErrors.MaxDepthExceeded);
            }
        }

        var siblings = await pages.ListActiveSiblingsAsync(command.NotebookId, command.ParentId, cancellationToken);
        var insertIndex = siblings.Count;
        if (command.AfterPageId is { } afterPageId)
        {
            var foundIndex = -1;
            for (var index = 0; index < siblings.Count; index++)
            {
                if (siblings[index].Id == afterPageId)
                {
                    foundIndex = index;
                    break;
                }
            }

            if (foundIndex < 0)
            {
                return Result.Failure<PageResponse>(PageErrors.AfterPageNotFound);
            }

            insertIndex = foundIndex + 1;
        }

        var title = PageInput.NormalizeTitle(command.Title);
        var explicitSlug = command.Slug is not null;
        var slug = explicitSlug
            ? PageInput.NormalizeSlug(command.Slug)
            : await AllocateAutoSlugAsync(command.NotebookId, PageSlug.FromTitle(title), cancellationToken);

        if (explicitSlug && await pages.SlugExistsAsync(command.NotebookId, slug, cancellationToken))
        {
            return Result.Failure<PageResponse>(PageErrors.SlugTaken);
        }

        var sortKey = PageSortKeys.KeyForInsert(siblings, insertIndex);
        var page = Page.Create(command.NotebookId, command.ParentId, kind, title, slug, sortKey, timeProvider.GetUtcNow());
        pages.Add(page);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            return Result.Failure<PageResponse>(PageErrors.SlugTaken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure<PageResponse>(CommonErrors.ConcurrencyConflict);
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(PageResponse.From(page));
    }

    private async Task<string> AllocateAutoSlugAsync(Guid notebookId, string baseSlug, CancellationToken cancellationToken)
    {
        if (!await pages.SlugExistsAsync(notebookId, baseSlug, cancellationToken))
        {
            return baseSlug;
        }

        var existing = (
            await pages.ListSlugsStartingWithAsync(notebookId, PageSlug.SuffixSearchPrefix(baseSlug), cancellationToken)
        ).ToHashSet(StringComparer.Ordinal);

        for (var suffix = 2; suffix < int.MaxValue; suffix++)
        {
            var candidate = PageSlug.WithSuffix(baseSlug, suffix);
            if (!existing.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Unable to allocate a unique page slug.");
    }
}
