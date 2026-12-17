using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.Shared;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.UserStorage;

public sealed record PresignUserUploadCommand(string FileName, string? ContentType, long SizeBytes, MediaKind? Kind = null)
    : IRequest<Result<PresignUploadResponse>>;

public sealed record CompleteUserUploadCommand(
    string StorageKey,
    string FileName,
    string? ContentType,
    long SizeBytes,
    string? Sha256,
    MediaKind? Kind = null,
    Guid? NotebookId = null
) : IRequest<Result<MediaAssetResponse>>;

public sealed class PresignUserUploadHandler(
    ICurrentUserService currentUserService,
    IUserStorageConfigRepository configRepository,
    IUserStorageSecretService secretService,
    IS3Presigner presigner,
    MediaOptions mediaOptions,
    TimeProvider timeProvider
) : IRequestHandler<PresignUserUploadCommand, Result<PresignUploadResponse>>
{
    public async Task<Result<PresignUploadResponse>> Handle(PresignUserUploadCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var userId = userResult.Value!.Id;
        var config = await configRepository.FindByUserIdAsync(userId, cancellationToken);
        if (config is null || !config.Enabled)
        {
            return Error.Validation("storage.not_configured", "Custom S3 object storage is not enabled.");
        }

        if (request.SizeBytes <= 0)
        {
            return MediaErrors.EmptyFile();
        }

        if (request.SizeBytes > mediaOptions.MaxFileSizeBytes)
        {
            return MediaErrors.FileTooLarge(mediaOptions.MaxFileSizeBytes);
        }

        if (
            !MediaFileRules.TryResolve(
                request.FileName,
                request.ContentType,
                request.Kind,
                out _,
                out var normalizedContentType,
                out var extension,
                out _
            )
        )
        {
            return MediaErrors.UnsupportedFileType("Unsupported file type or mismatched media kind.");
        }

        var now = timeProvider.GetUtcNow();
        var storageKey = $"sharpnote/{userId:N}/{now:yyyy/MM}/{Guid.NewGuid():N}{extension}";
        var secretResult = secretService.UnprotectForUser(userId, config.EncryptedSecretAccessKey);
        if (secretResult.Error is { } secretError)
        {
            return secretError;
        }

        var uploadUrl = presigner.PresignPut(config, secretResult.Value!, storageKey, normalizedContentType, expiresSeconds: 600);
        var publicUrl = string.IsNullOrWhiteSpace(config.PublicBaseUrl) ? null : $"{config.PublicBaseUrl}/{storageKey}";

        return Result.Success(new PresignUploadResponse(uploadUrl, storageKey, normalizedContentType, publicUrl));
    }
}

public sealed class CompleteUserUploadHandler(
    ICurrentUserService currentUserService,
    IUserStorageConfigRepository configRepository,
    IMediaAssetRepository mediaAssets,
    MediaOptions mediaOptions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : IRequestHandler<CompleteUserUploadCommand, Result<MediaAssetResponse>>
{
    public async Task<Result<MediaAssetResponse>> Handle(CompleteUserUploadCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var userId = userResult.Value!.Id;
        var config = await configRepository.FindByUserIdAsync(userId, cancellationToken);
        if (config is null || !config.Enabled)
        {
            return Error.Validation("storage.not_configured", "Custom S3 object storage is not enabled.");
        }

        if (request.SizeBytes <= 0)
        {
            return MediaErrors.EmptyFile();
        }

        if (request.SizeBytes > mediaOptions.MaxFileSizeBytes)
        {
            return MediaErrors.FileTooLarge(mediaOptions.MaxFileSizeBytes);
        }

        var expectedPrefix = $"sharpnote/{userId:N}/";
        if (string.IsNullOrWhiteSpace(request.StorageKey) || !request.StorageKey.StartsWith(expectedPrefix, StringComparison.Ordinal))
        {
            return Error.Validation("storage.invalid_key", "Storage key does not belong to the current user.");
        }

        if (
            !MediaFileRules.TryResolve(
                request.FileName,
                request.ContentType,
                request.Kind,
                out var kind,
                out var normalizedContentType,
                out _,
                out var sanitizedFileName
            )
        )
        {
            return MediaErrors.UnsupportedFileType("Unsupported file type or mismatched media kind.");
        }

        var sha256 =
            !string.IsNullOrWhiteSpace(request.Sha256) && request.Sha256.Trim().Length == MediaAsset.Sha256Length
                ? request.Sha256.Trim().ToLowerInvariant()
                : new string('0', MediaAsset.Sha256Length);

        var externalUrl = string.IsNullOrWhiteSpace(config.PublicBaseUrl) ? null : $"{config.PublicBaseUrl}/{request.StorageKey}";
        var now = timeProvider.GetUtcNow();
        var asset = MediaAsset.CreateUserS3(
            userId,
            kind,
            request.StorageKey,
            sanitizedFileName,
            normalizedContentType,
            request.SizeBytes,
            sha256,
            externalUrl,
            now,
            request.NotebookId
        );

        mediaAssets.Add(asset);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(
            new MediaAssetResponse(
                asset.Id,
                MediaFileRules.FormatKind(asset.Kind),
                externalUrl ?? $"/api/media/{asset.Id}",
                asset.FileName,
                asset.ContentType,
                asset.SizeBytes,
                asset.CreatedAtUtc
            )
        );
    }
}
