using System.Security.Cryptography;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.UploadMedia;

public sealed record UploadMediaCommand(
    string FileName,
    string? ContentType,
    long Length,
    Stream Content,
    MediaKind? Kind = null,
    Guid? NotebookId = null
) : IRequest<Result<MediaAssetResponse>>;

public sealed class UploadMediaHandler(
    ICurrentUserService currentUserService,
    IMediaAssetRepository mediaAssets,
    IMediaStorage mediaStorage,
    IUnitOfWork unitOfWork,
    MediaOptions options,
    TimeProvider timeProvider
) : IRequestHandler<UploadMediaCommand, Result<MediaAssetResponse>>
{
    private static readonly SemaphoreSlim QuotaGate = new(1, 1);

    public async Task<Result<MediaAssetResponse>> Handle(UploadMediaCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        if (request.Length <= 0)
        {
            return MediaErrors.EmptyFile();
        }

        if (request.Length > options.MaxFileSizeBytes)
        {
            return MediaErrors.FileTooLarge(options.MaxFileSizeBytes);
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
                while ((read = await request.Content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    actualBytes += read;
                    if (actualBytes > options.MaxFileSizeBytes)
                    {
                        return MediaErrors.FileTooLarge(options.MaxFileSizeBytes);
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

            await QuotaGate.WaitAsync(cancellationToken);
            try
            {
                string storageKey;
                var wroteNewFile = false;
                var existing = await mediaAssets.FindLocalBySha256Async(sha256, cancellationToken);
                if (existing is not null && await mediaStorage.ExistsAsync(existing.StorageKey, cancellationToken))
                {
                    storageKey = existing.StorageKey;
                }
                else
                {
                    var usedBytes = await mediaAssets.GetTotalLocalStorageBytesAsync(cancellationToken);
                    if (usedBytes + actualBytes > options.MaxTotalStorageBytes)
                    {
                        return MediaErrors.StorageQuotaExceeded();
                    }

                    storageKey = $"media/{sha256[..2]}/{sha256}{extension}";
                    await using var readStream = new FileStream(
                        tempFilePath,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        81920,
                        FileOptions.Asynchronous
                    );
                    await mediaStorage.SaveAsync(storageKey, readStream, cancellationToken);
                    wroteNewFile = true;
                }

                var now = timeProvider.GetUtcNow();
                var asset = MediaAsset.CreateLocal(
                    userResult.Value!.Id,
                    kind,
                    storageKey,
                    sanitizedFileName,
                    normalizedContentType,
                    actualBytes,
                    sha256,
                    now,
                    request.NotebookId
                );

                try
                {
                    mediaAssets.Add(asset);
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch
                {
                    if (wroteNewFile)
                    {
                        try
                        {
                            await mediaStorage.DeleteAsync(storageKey, CancellationToken.None);
                        }
                        catch (IOException) { }
                    }

                    throw;
                }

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
            finally
            {
                QuotaGate.Release();
            }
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
}
