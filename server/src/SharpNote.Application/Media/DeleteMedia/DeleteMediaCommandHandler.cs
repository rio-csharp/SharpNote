using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Application.Media.DeleteMedia;

public sealed class DeleteMediaCommandHandler(
    ICurrentUserService currentUserService,
    IMediaAssetRepository mediaAssets,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : IRequestHandler<DeleteMediaCommand, Result>
{
    public async Task<Result> Handle(DeleteMediaCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var asset = await mediaAssets.FindByIdAsync(request.Id, cancellationToken);
        if (asset is null)
        {
            return MediaErrors.NotFound();
        }

        if (asset.OwnerUserId != userResult.Value!.Id)
        {
            return MediaErrors.Forbidden();
        }

        mediaAssets.EnqueueStorageDeletions([asset.StorageKey], timeProvider.GetUtcNow());
        mediaAssets.Remove(asset);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
