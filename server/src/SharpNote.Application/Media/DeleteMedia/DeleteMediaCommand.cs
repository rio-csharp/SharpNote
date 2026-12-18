using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.Shared;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.DeleteMedia;

public sealed record DeleteMediaCommand(Guid Id) : IRequest<Result>;

public sealed class DeleteMediaHandler(
    ICurrentUserService currentUserService,
    IMediaAssetRepository mediaAssets,
    IMediaStorage mediaStorage,
    IUnitOfWork unitOfWork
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

        var storageProvider = asset.StorageProvider;
        var storageKey = asset.StorageKey;

        if (storageProvider == MediaStorageProvider.Local)
        {
            await MediaLocalStorageGate.Lock.WaitAsync(cancellationToken);
            try
            {
                mediaAssets.Remove(asset);
                await unitOfWork.SaveChangesAsync(cancellationToken);

                var remainingRefs = await mediaAssets.CountLocalByStorageKeyAsync(storageKey, cancellationToken);
                if (remainingRefs == 0)
                {
                    await mediaStorage.DeleteAsync(storageKey, cancellationToken);
                }
            }
            finally
            {
                MediaLocalStorageGate.Lock.Release();
            }
        }
        else
        {
            mediaAssets.Remove(asset);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
