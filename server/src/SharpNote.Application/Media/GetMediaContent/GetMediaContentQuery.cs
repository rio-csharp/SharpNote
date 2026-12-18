using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.Shared;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.GetMediaContent;

public sealed record MediaContentResult(
    Stream? Content,
    string ContentType,
    string FileName,
    string Sha256,
    long SizeBytes,
    string? RedirectUrl
);

public sealed record GetMediaContentQuery(Guid Id, long? Exp = null, string? Sig = null, string? AccessCode = null)
    : IRequest<Result<MediaContentResult>>;

public sealed class GetMediaContentHandler(
    ICurrentUserService currentUserService,
    IMediaAssetRepository mediaAssets,
    IMediaStorage mediaStorage,
    IMediaAccessEvaluator accessEvaluator,
    IMediaUrlSigner urlSigner,
    IUserStorageConfigRepository storageConfigs,
    IUserStorageSecretService secretService,
    IS3Presigner s3Presigner
) : IRequestHandler<GetMediaContentQuery, Result<MediaContentResult>>
{
    public async Task<Result<MediaContentResult>> Handle(GetMediaContentQuery request, CancellationToken cancellationToken)
    {
        var asset = await mediaAssets.FindByIdAsync(request.Id, cancellationToken);
        if (asset is null)
        {
            return MediaErrors.NotFound();
        }

        var authorizedBySignature =
            request.Exp is { } exp && !string.IsNullOrWhiteSpace(request.Sig) && urlSigner.Verify(asset.Id, exp, request.Sig);

        if (!authorizedBySignature)
        {
            var userResult = await currentUserService.ResolveOptionalAsync(cancellationToken);
            var user = userResult.IsSuccess ? userResult.Value : null;
            var canRead = await accessEvaluator.CanReadAsync(asset, user, request.AccessCode, cancellationToken);
            if (!canRead)
            {
                return MediaErrors.NotFound();
            }

            if (accessEvaluator.IsRestrictedPrivateS3(asset, user))
            {
                return MediaErrors.Forbidden();
            }
        }

        if (asset.StorageProvider == MediaStorageProvider.UserS3)
        {
            if (!string.IsNullOrWhiteSpace(asset.ExternalUrl))
            {
                return Result.Success(
                    new MediaContentResult(null, asset.ContentType, asset.FileName, asset.Sha256, asset.SizeBytes, asset.ExternalUrl)
                );
            }

            var config = await storageConfigs.FindByUserIdAsync(asset.OwnerUserId, cancellationToken);
            if (config is null)
            {
                return MediaErrors.NotFound();
            }

            var secretResult = secretService.UnprotectForUser(
                asset.OwnerUserId,
                config.EncryptedSecretAccessKey,
                returnForbiddenWhenLocked: true
            );
            if (secretResult.Error is { } secretError)
            {
                return secretError;
            }

            var signedUrl = s3Presigner.PresignGet(config, secretResult.Value!, asset.StorageKey, expiresSeconds: 900);
            return Result.Success(
                new MediaContentResult(null, asset.ContentType, asset.FileName, asset.Sha256, asset.SizeBytes, signedUrl)
            );
        }

        var stream = await mediaStorage.OpenReadAsync(asset.StorageKey, cancellationToken);
        if (stream is null)
        {
            return MediaErrors.NotFound();
        }

        return Result.Success(new MediaContentResult(stream, asset.ContentType, asset.FileName, asset.Sha256, asset.SizeBytes, null));
    }
}
