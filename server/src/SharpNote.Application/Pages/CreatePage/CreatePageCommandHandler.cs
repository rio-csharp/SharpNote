using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;
using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Pages.CreatePage;

public sealed class CreatePageCommandHandler(
    IPageAccessResolver accessResolver,
    IPageRepository pages,
    IPageSlugAllocator slugAllocator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<CreatePageCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(CreatePageCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var grant = await accessResolver.RequireWriteNotebookAsync(command.NotebookId, cancellationToken, lockForUpdate: true);
        if (!grant.IsSuccess)
        {
            return grant.Error;
        }

        var kind = PageKind.Document;
        if (command.Kind is not null && !PageKindNames.TryParse(command.Kind, out kind))
        {
            return PageErrors.InvalidKind;
        }

        IReadOnlyList<Page>? activePages = null;
        if (command.ParentId is { } parentId)
        {
            activePages = await pages.ListActiveByNotebookAsync(command.NotebookId, cancellationToken);
            var byId = activePages.ToDictionary(candidate => candidate.Id);
            if (!byId.ContainsKey(parentId))
            {
                return PageErrors.ParentNotFound;
            }

            if (PageHierarchy.DepthOf(parentId, byId) + 1 > Page.MaxDepth)
            {
                return PageErrors.MaxDepthExceeded;
            }
        }

        var siblings = activePages is not null
            ? activePages.Where(candidate => candidate.ParentId == command.ParentId).ToList()
            : await pages.ListActiveSiblingsAsync(command.NotebookId, command.ParentId, cancellationToken);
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
                return PageErrors.AfterPageNotFound;
            }

            insertIndex = foundIndex + 1;
        }

        var title = PageInput.NormalizeTitle(command.Title);
        var explicitSlug = command.Slug is not null;
        var slug = explicitSlug
            ? PageInput.NormalizeSlug(command.Slug)
            : await slugAllocator.AllocateAsync(command.NotebookId, title, cancellationToken);

        if (explicitSlug && await pages.SlugExistsAsync(command.NotebookId, slug, cancellationToken))
        {
            return PageErrors.SlugTaken;
        }

        var sortKey = SortKeys.KeyForInsert(siblings, insertIndex);
        var page = Page.Create(command.NotebookId, command.ParentId, kind, title, slug, sortKey, timeProvider.GetUtcNow());
        pages.Add(page);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            return PageErrors.SlugTaken;
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(PageResponse.From(page));
    }
}
