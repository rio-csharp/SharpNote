using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.UpdatePage;

public sealed class UpdatePageCommandHandler(IPageAccessResolver accessResolver, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : ICommandHandler<UpdatePageCommand, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(UpdatePageCommand command, CancellationToken cancellationToken)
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

        page.Update(PageInput.NormalizeTitle(command.Title), command.IsArchived ?? page.IsArchived, timeProvider.GetUtcNow());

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
