using Microsoft.Extensions.Logging;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Application.Media.DeleteMedia;

public sealed class DeleteMediaCommandHandler(
    ICurrentUserService currentUserService,
    IMediaAssetRepository mediaAssets,
    IMediaStorage mediaStorage,
    IUnitOfWork unitOfWork,
    ILogger<DeleteMediaCommandHandler> logger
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

        var storageKey = asset.StorageKey;
        mediaAssets.Remove(asset);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        try
        {
            await mediaStorage.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to delete storage object {StorageKey} for media asset {MediaAssetId}.", storageKey, asset.Id);
        }

        return Result.Success();
    }
}
