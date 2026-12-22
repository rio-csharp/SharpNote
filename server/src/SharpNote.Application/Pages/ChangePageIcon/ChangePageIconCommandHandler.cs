using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.ChangePageIcon;

public sealed class ChangePageIconCommandHandler(IPageAccessResolver accessResolver, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : ICommandHandler<ChangePageIconCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(ChangePageIconCommand command, CancellationToken cancellationToken)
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

        page.ChangeIcon(command.Icon, timeProvider.GetUtcNow());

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
