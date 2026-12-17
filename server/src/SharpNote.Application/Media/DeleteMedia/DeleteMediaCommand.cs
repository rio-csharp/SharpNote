using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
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

        mediaAssets.Remove(asset);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (storageProvider == MediaStorageProvider.Local)
        {
            var remainingRefs = await mediaAssets.CountLocalByStorageKeyAsync(storageKey, cancellationToken);
            if (remainingRefs == 0)
            {
                await mediaStorage.DeleteAsync(storageKey, cancellationToken);
            }
        }

        return Result.Success();
    }
}
