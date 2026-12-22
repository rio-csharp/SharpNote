using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.Shared;

namespace SharpNote.Application.Media.GetMediaContent;

public sealed class GetMediaContentQueryHandler(
    ICurrentUserService currentUserService,
    IMediaAssetRepository mediaAssets,
    IMediaStorage mediaStorage,
    IMediaAccessEvaluator accessEvaluator
) : IRequestHandler<GetMediaContentQuery, Result<MediaContentResult>>
{
    public async Task<Result<MediaContentResult>> Handle(GetMediaContentQuery request, CancellationToken cancellationToken)
    {
        var asset = await mediaAssets.FindByIdAsync(request.Id, cancellationToken);
        if (asset is null)
        {
            return MediaErrors.NotFound();
        }

        var userResult = await currentUserService.ResolveOptionalAsync(cancellationToken);
        var user = userResult.IsSuccess ? userResult.Value : null;
        var canRead = await accessEvaluator.CanReadAsync(asset, user, request.AccessCode, cancellationToken);
        if (!canRead)
        {
            return MediaErrors.NotFound();
        }

        if (MatchesIfNoneMatch(request.IfNoneMatch, asset.Sha256))
        {
            return Result.Success(
                new MediaContentResult(
                    null,
                    asset.ContentType,
                    asset.FileName,
                    asset.Sha256,
                    asset.SizeBytes,
                    NotModified: true,
                    StorageKey: asset.StorageKey
                )
            );
        }

        if (request.MetadataOnly)
        {
            return Result.Success(
                new MediaContentResult(null, asset.ContentType, asset.FileName, asset.Sha256, asset.SizeBytes, StorageKey: asset.StorageKey)
            );
        }

        Stream? stream;
        try
        {
            stream = await mediaStorage.OpenReadAsync(asset.StorageKey, cancellationToken);
        }
        catch (Exception ex)
            when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return MediaErrors.StorageUnavailable();
        }

        if (stream is null)
        {
            return MediaErrors.NotFound();
        }

        return Result.Success(new MediaContentResult(stream, asset.ContentType, asset.FileName, asset.Sha256, asset.SizeBytes));
    }

    private static bool MatchesIfNoneMatch(string? ifNoneMatch, string sha256)
    {
        if (string.IsNullOrWhiteSpace(ifNoneMatch))
        {
            return false;
        }

        var expected = $"\"{sha256}\"";
        foreach (var raw in ifNoneMatch.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.Equals(raw, "*", StringComparison.Ordinal))
            {
                return true;
            }

            var candidate = raw.StartsWith("W/", StringComparison.Ordinal) ? raw[2..].Trim() : raw;
            if (string.Equals(candidate, expected, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
