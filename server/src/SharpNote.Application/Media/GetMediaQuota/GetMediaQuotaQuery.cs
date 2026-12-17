using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Application.Media.GetMediaQuota;

public sealed record GetMediaQuotaQuery : IRequest<Result<MediaQuotaResponse>>;

public sealed class GetMediaQuotaHandler(ICurrentUserService currentUserService, IMediaAssetRepository mediaAssets, MediaOptions options)
    : IRequestHandler<GetMediaQuotaQuery, Result<MediaQuotaResponse>>
{
    public async Task<Result<MediaQuotaResponse>> Handle(GetMediaQuotaQuery request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var usedBytes = await mediaAssets.GetTotalLocalStorageBytesAsync(cancellationToken);
        var remainingBytes = Math.Max(0, options.MaxTotalStorageBytes - usedBytes);
        return Result.Success(new MediaQuotaResponse(usedBytes, options.MaxTotalStorageBytes, remainingBytes, options.MaxFileSizeBytes));
    }
}
