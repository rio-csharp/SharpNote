using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Application.Media.GetMediaQuota;

public sealed class GetMediaQuotaQueryHandler(
    ICurrentUserService currentUserService,
    IMediaAssetRepository mediaAssets,
    MediaOptions options
) : IRequestHandler<GetMediaQuotaQuery, Result<MediaQuotaResponse>>
{
    public async Task<Result<MediaQuotaResponse>> Handle(GetMediaQuotaQuery request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var user = userResult.Value!;
        var usedBytes = await mediaAssets.GetUserStorageBytesAsync(user.Id, cancellationToken);
        var remainingBytes = Math.Max(0, user.StorageQuotaBytes - usedBytes);
        var maxFileSizeBytes = Math.Min(user.MaxFileSizeBytes, options.MaxFileSizeBytes);
        return Result.Success(new MediaQuotaResponse(usedBytes, user.StorageQuotaBytes, remainingBytes, maxFileSizeBytes));
    }
}
