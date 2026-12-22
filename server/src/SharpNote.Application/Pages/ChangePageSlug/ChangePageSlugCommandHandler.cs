using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.ChangePageSlug;

public sealed class ChangePageSlugCommandHandler(
    IPageAccessResolver accessResolver,
    IPageReadStore pageReadStore,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ChangePageSlugCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(ChangePageSlugCommand command, CancellationToken cancellationToken)
    {
        var slug = PageSlug.Normalize(command.Slug);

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

        if (string.Equals(page.Slug, slug, StringComparison.Ordinal))
        {
            return Result.Success(PageResponse.From(page));
        }

        var existing = await pageReadStore.FindBySlugAsync(page.NotebookId, slug, cancellationToken);
        if (existing is not null && existing.Id != page.Id)
        {
            return existing.IsTrashed ? PageErrors.SlugTakenInTrash : PageErrors.SlugTaken;
        }

        page.ChangeSlug(slug, timeProvider.GetUtcNow());

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            unitOfWork.DiscardChanges();
            var conflict = await pageReadStore.FindBySlugAsync(page.NotebookId, slug, cancellationToken);
            return conflict?.IsTrashed == true ? PageErrors.SlugTakenInTrash : PageErrors.SlugTaken;
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        return Result.Success(PageResponse.From(page));
    }
}
