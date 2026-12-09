using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;

namespace SharpNote.Application.Pages.ChangePageSlug;

public sealed class ChangePageSlugCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IPageRepository pages,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ChangePageSlugCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(ChangePageSlugCommand command, CancellationToken cancellationToken)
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
        if (page.IsTrashed)
        {
            return Result.Failure<PageResponse>(PageErrors.InTrash);
        }

        var slug = PageInput.NormalizeSlug(command.Slug);
        if (slug != page.Slug && await pages.SlugExistsAsync(page.NotebookId, slug, cancellationToken))
        {
            return Result.Failure<PageResponse>(PageErrors.SlugTaken);
        }

        page.ChangeSlug(slug, timeProvider.GetUtcNow());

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
}
