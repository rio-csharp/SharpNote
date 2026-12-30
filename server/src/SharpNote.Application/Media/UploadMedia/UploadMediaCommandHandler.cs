using System.Security.Cryptography;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.UploadMedia;

public sealed class UploadMediaCommandHandler(
    ICurrentUserService currentUserService,
    IUserRepository users,
    INotebookReadStore notebookReadStore,
    INotebookRepository notebooks,
    IMediaAssetRepository mediaAssets,
    IMediaStorage mediaStorage,
    IUnitOfWork unitOfWork,
    MediaOptions options,
    TimeProvider timeProvider
) : ICommandHandler<UploadMediaCommand, Result<MediaAssetResponse>>
{
    public async Task<Result<MediaAssetResponse>> Handle(UploadMediaCommand request, CancellationToken cancellationToken)
    {
        var ownerResult = await ResolveOwnerAsync(request, cancellationToken);
        if (!ownerResult.IsSuccess)
        {
            return ownerResult.Error;
        }

        var owner = ownerResult.Value!;

        if (request.NotebookId is { } notebookId)
        {
            var notebook = await notebookReadStore.FindByIdAsync(notebookId, cancellationToken);
            if (notebook is null || notebook.OwnerId != owner.Id)
            {
                return NotebookErrors.NotFound;
            }

            if (notebook.IsTrashed)
            {
                return NotebookErrors.InTrash;
            }
        }

        var maxFileSizeBytes = Math.Min(owner.MaxFileSizeBytes, options.MaxFileSizeBytes);
        if (request.Length <= 0)
        {
            return MediaErrors.EmptyFile();
        }

        if (request.Length > maxFileSizeBytes)
        {
            return MediaErrors.FileTooLarge(maxFileSizeBytes);
        }

        if (
            !MediaFileRules.TryResolve(
                request.FileName,
                request.ContentType,
                request.Kind,
                out var kind,
                out var normalizedContentType,
                out var extension,
                out var sanitizedFileName
            )
        )
        {
            return MediaErrors.UnsupportedFileType("Unsupported file type or mismatched media kind.");
        }

        var tempFilePath = Path.Combine(Path.GetTempPath(), $"sharpnote-upload-{Guid.NewGuid():N}.tmp");
        try
        {
            var staged = await StageToTempFileAsync(request.Content, tempFilePath, maxFileSizeBytes, cancellationToken);
            if (!staged.IsSuccess)
            {
                return staged.Error;
            }

            var (actualBytes, sha256) = staged.Value!;
            var now = timeProvider.GetUtcNow();
            var precheckError = await CheckStorageLimitsAsync(owner, actualBytes, now, cancellationToken);
            if (precheckError is not null)
            {
                return precheckError;
            }

            var assetId = Guid.CreateVersion7();
            var storageKey = $"media/{owner.Id:N}/{assetId:N}{extension}";

            try
            {
                await using var readStream = new FileStream(
                    tempFilePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    81920,
                    FileOptions.Asynchronous
                );
                await mediaStorage.SaveAsync(storageKey, readStream, normalizedContentType, cancellationToken);
            }
            catch (Exception ex)
                when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                return MediaErrors.StorageUnavailable();
            }

            Result<MediaAssetResponse> persisted;
            try
            {
                persisted = await PersistAssetAsync(
                    request,
                    owner,
                    kind,
                    storageKey,
                    sanitizedFileName,
                    normalizedContentType,
                    actualBytes,
                    sha256,
                    now,
                    assetId,
                    cancellationToken
                );
            }
            catch
            {
                await CleanupObjectBestEffortAsync(storageKey);
                throw;
            }

            if (!persisted.IsSuccess)
            {
                await CleanupObjectBestEffortAsync(storageKey);
            }

            return persisted;
        }
        finally
        {
            if (File.Exists(tempFilePath))
            {
                try
                {
                    File.Delete(tempFilePath);
                }
                catch (IOException) { }
            }
        }
    }

    private async Task<Result<User>> ResolveOwnerAsync(UploadMediaCommand request, CancellationToken cancellationToken)
    {
        if (request.OwnerUserId is { } explicitOwnerId)
        {
            var foundOwner = await users.FindByIdAsync(explicitOwnerId, cancellationToken);
            return foundOwner is null ? MediaErrors.InvalidUploadTicket() : Result.Success(foundOwner);
        }

        return await currentUserService.RequireAsync(cancellationToken);
    }

    private static async Task<Result<(long ActualBytes, string Sha256)>> StageToTempFileAsync(
        Stream content,
        string tempFilePath,
        long maxFileSizeBytes,
        CancellationToken cancellationToken
    )
    {
        long actualBytes = 0;
        string sha256;

        using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        await using (
            var tempStream = new FileStream(
                tempFilePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous
            )
        )
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                actualBytes += read;
                if (actualBytes > maxFileSizeBytes)
                {
                    return MediaErrors.FileTooLarge(maxFileSizeBytes);
                }

                sha.AppendData(buffer, 0, read);
                await tempStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            sha256 = Convert.ToHexStringLower(sha.GetHashAndReset());
        }

        if (actualBytes <= 0)
        {
            return MediaErrors.EmptyFile();
        }

        return Result.Success((actualBytes, sha256));
    }

    private async Task<Result<MediaAssetResponse>> PersistAssetAsync(
        UploadMediaCommand request,
        User owner,
        MediaKind kind,
        string storageKey,
        string sanitizedFileName,
        string normalizedContentType,
        long actualBytes,
        string sha256,
        DateTimeOffset now,
        Guid assetId,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        if (request.NotebookId is { } lockedNotebookId)
        {
            var currentNotebook = await notebooks.FindForUpdateAsync(lockedNotebookId, cancellationToken);
            if (currentNotebook is null || currentNotebook.OwnerId != owner.Id)
            {
                return NotebookErrors.NotFound;
            }

            if (currentNotebook.IsTrashed)
            {
                return NotebookErrors.InTrash;
            }
        }

        await mediaAssets.AcquireInstanceQuotaLockAsync(cancellationToken);
        var lockedOwner = await users.FindForUpdateAsync(owner.Id, cancellationToken);
        if (lockedOwner is null)
        {
            return request.OwnerUserId is not null ? MediaErrors.InvalidUploadTicket() : MediaErrors.Forbidden();
        }

        var limitError = await CheckStorageLimitsAsync(lockedOwner, actualBytes, now, cancellationToken);
        if (limitError is not null)
        {
            return limitError;
        }

        var asset = MediaAsset.Create(
            lockedOwner.Id,
            kind,
            storageKey,
            sanitizedFileName,
            normalizedContentType,
            actualBytes,
            sha256,
            now,
            request.NotebookId,
            assetId
        );

        mediaAssets.Add(asset);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(
            new MediaAssetResponse(
                asset.Id,
                MediaFileRules.FormatKind(asset.Kind),
                $"/api/media/{asset.Id}",
                asset.FileName,
                asset.ContentType,
                asset.SizeBytes,
                asset.CreatedAtUtc
            )
        );
    }

    private async Task<Error?> CheckStorageLimitsAsync(User user, long actualBytes, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var maxBytes = Math.Min(user.MaxFileSizeBytes, options.MaxFileSizeBytes);
        if (actualBytes > maxBytes)
        {
            return MediaErrors.FileTooLarge(maxBytes);
        }

        var userUsedBytes = await mediaAssets.GetUserStorageBytesAsync(user.Id, cancellationToken);
        if (userUsedBytes + actualBytes > user.StorageQuotaBytes)
        {
            return MediaErrors.StorageQuotaExceeded();
        }

        var totalUsedBytes = await mediaAssets.GetTotalStorageBytesAsync(cancellationToken);
        if (totalUsedBytes + actualBytes > options.MaxTotalStorageBytes)
        {
            return MediaErrors.InstanceStorageLimitReached();
        }

        if (options.DailyUploadLimitBytes > 0)
        {
            var dayStartUtc = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
            var dailyUsedBytes = await mediaAssets.GetStorageBytesSinceAsync(dayStartUtc, cancellationToken);
            if (dailyUsedBytes + actualBytes > options.DailyUploadLimitBytes)
            {
                return MediaErrors.InstanceStorageLimitReached();
            }
        }

        return null;
    }

    private async Task CleanupObjectBestEffortAsync(string storageKey)
    {
        try
        {
            await mediaStorage.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch { }
    }
}
