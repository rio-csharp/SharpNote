using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.ChangePageTitle;

public sealed class ChangePageTitleCommandHandler(IPageAccessResolver accessResolver, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : ICommandHandler<ChangePageTitleCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(ChangePageTitleCommand command, CancellationToken cancellationToken)
    {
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

        page.ChangeTitle(command.Title, timeProvider.GetUtcNow());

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
