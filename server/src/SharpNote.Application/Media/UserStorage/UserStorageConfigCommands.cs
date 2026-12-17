using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.Shared;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.UserStorage;

public sealed record GetUserStorageConfigQuery : IRequest<Result<UserStorageConfigResponse>>;

public sealed record UpsertUserStorageConfigCommand(
    bool Enabled,
    string Endpoint,
    string Region,
    string Bucket,
    string AccessKeyId,
    string? SecretAccessKey,
    string? PublicBaseUrl,
    bool ForcePathStyle
) : IRequest<Result<UserStorageConfigResponse>>;

public sealed record DeleteUserStorageConfigCommand : IRequest<Result>;

public sealed class GetUserStorageConfigHandler(ICurrentUserService currentUserService, IUserStorageConfigRepository repository)
    : IRequestHandler<GetUserStorageConfigQuery, Result<UserStorageConfigResponse>>
{
    public async Task<Result<UserStorageConfigResponse>> Handle(GetUserStorageConfigQuery request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var config = await repository.FindByUserIdAsync(userResult.Value!.Id, cancellationToken);
        if (config is null)
        {
            return Result.Success(
                new UserStorageConfigResponse(false, string.Empty, "auto", string.Empty, string.Empty, false, null, true, null)
            );
        }

        return Result.Success(
            new UserStorageConfigResponse(
                config.Enabled,
                config.Endpoint,
                config.Region,
                config.Bucket,
                config.AccessKeyId,
                !string.IsNullOrEmpty(config.EncryptedSecretAccessKey),
                config.PublicBaseUrl,
                config.ForcePathStyle,
                config.UpdatedAtUtc
            )
        );
    }
}

public sealed class UpsertUserStorageConfigHandler(
    ICurrentUserService currentUserService,
    IUserStorageConfigRepository repository,
    IUserStorageSecretService secretService,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : IRequestHandler<UpsertUserStorageConfigCommand, Result<UserStorageConfigResponse>>
{
    public async Task<Result<UserStorageConfigResponse>> Handle(UpsertUserStorageConfigCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var userId = userResult.Value!.Id;
        var endpoint = request.Endpoint.Trim().TrimEnd('/');
        var region = string.IsNullOrWhiteSpace(request.Region) ? "auto" : request.Region.Trim();
        var bucket = request.Bucket.Trim();
        var accessKeyId = request.AccessKeyId.Trim();
        var publicBaseUrl = string.IsNullOrWhiteSpace(request.PublicBaseUrl) ? null : request.PublicBaseUrl.Trim().TrimEnd('/');

        if (
            endpoint.Length > UserStorageConfig.MaxEndpointLength
            || !Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri)
            || endpointUri.Scheme is not ("http" or "https")
            || endpointUri.AbsolutePath.Length > 1
        )
        {
            return Error.Validation("storage.invalid_endpoint", "Endpoint must be a valid http(s) origin URL without a path.");
        }

        if (region.Length > UserStorageConfig.MaxRegionLength)
        {
            return Error.Validation("storage.invalid_region", $"Region cannot exceed {UserStorageConfig.MaxRegionLength} characters.");
        }

        if (string.IsNullOrWhiteSpace(bucket) || bucket.Length > UserStorageConfig.MaxBucketLength)
        {
            return Error.Validation("storage.invalid_bucket", "Bucket name is required.");
        }

        if (string.IsNullOrWhiteSpace(accessKeyId) || accessKeyId.Length > UserStorageConfig.MaxAccessKeyLength)
        {
            return Error.Validation("storage.invalid_access_key", "Access Key ID is required.");
        }

        if (
            publicBaseUrl is not null
            && (
                publicBaseUrl.Length > UserStorageConfig.MaxPublicBaseUrlLength
                || !Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var pubUri)
                || pubUri.Scheme is not ("http" or "https")
            )
        )
        {
            return Error.Validation("storage.invalid_public_base_url", "Public base URL must be a valid http(s) URL.");
        }

        var existing = await repository.FindByUserIdAsync(userId, cancellationToken);
        var secretTrimmed = string.IsNullOrWhiteSpace(request.SecretAccessKey) ? null : request.SecretAccessKey.Trim();

        if (existing is null && secretTrimmed is null)
        {
            return Error.Validation("storage.secret_required", "Secret Access Key is required when creating storage configuration.");
        }

        string? encryptedSecret = null;
        if (secretTrimmed is not null)
        {
            var protectedResult = await secretService.ProtectForUserAsync(userId, secretTrimmed, cancellationToken);
            if (protectedResult.Error is { } protectError)
            {
                return protectError;
            }

            encryptedSecret = protectedResult.Value;
        }

        var now = timeProvider.GetUtcNow();

        UserStorageConfig saved;
        if (existing is null)
        {
            saved = UserStorageConfig.Create(
                userId,
                request.Enabled,
                endpoint,
                region,
                bucket,
                accessKeyId,
                encryptedSecret!,
                publicBaseUrl,
                request.ForcePathStyle,
                now
            );
            repository.Add(saved);
        }
        else
        {
            existing.Update(
                request.Enabled,
                endpoint,
                region,
                bucket,
                accessKeyId,
                encryptedSecret,
                publicBaseUrl,
                request.ForcePathStyle,
                now
            );
            saved = existing;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(
            new UserStorageConfigResponse(
                saved.Enabled,
                saved.Endpoint,
                saved.Region,
                saved.Bucket,
                saved.AccessKeyId,
                true,
                saved.PublicBaseUrl,
                saved.ForcePathStyle,
                saved.UpdatedAtUtc
            )
        );
    }
}

public sealed class DeleteUserStorageConfigHandler(
    ICurrentUserService currentUserService,
    IUserStorageConfigRepository repository,
    IUnitOfWork unitOfWork
) : IRequestHandler<DeleteUserStorageConfigCommand, Result>
{
    public async Task<Result> Handle(DeleteUserStorageConfigCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var existing = await repository.FindByUserIdAsync(userResult.Value!.Id, cancellationToken);
        if (existing is not null)
        {
            repository.Remove(existing);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
