using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.Shared;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Media.SignMediaUrls;

public sealed record SignMediaUrlsResponse(IReadOnlyDictionary<string, string> Urls, IReadOnlyList<string> RestrictedIds);

public sealed record SignMediaUrlsCommand(IReadOnlyList<Guid> Ids, string? AccessCode = null) : IRequest<Result<SignMediaUrlsResponse>>;

public sealed class SignMediaUrlsHandler(
    ICurrentUserService currentUserService,
    IMediaAssetRepository mediaAssets,
    IMediaAccessEvaluator accessEvaluator,
    IMediaUrlSigner urlSigner
) : IRequestHandler<SignMediaUrlsCommand, Result<SignMediaUrlsResponse>>
{
    private static readonly TimeSpan SignedUrlLifetime = TimeSpan.FromHours(1);

    public async Task<Result<SignMediaUrlsResponse>> Handle(SignMediaUrlsCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.ResolveOptionalAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var uniqueIds = request.Ids.Distinct().Take(100).ToArray();
        if (uniqueIds.Length == 0)
        {
            return Result.Success(new SignMediaUrlsResponse(new Dictionary<string, string>(), []));
        }

        var user = userResult.Value;
        var assets = await mediaAssets.FindByIdsAsync(uniqueIds, cancellationToken);
        var notebookCache = new Dictionary<Guid, Notebook?>();
        var urls = new Dictionary<string, string>(StringComparer.Ordinal);
        var restricted = new List<string>();

        foreach (var asset in assets)
        {
            if (!await accessEvaluator.CanReadAsync(asset, user, request.AccessCode, cancellationToken, notebookCache))
            {
                continue;
            }

            if (accessEvaluator.IsRestrictedPrivateS3(asset, user))
            {
                restricted.Add(asset.Id.ToString());
                continue;
            }

            urls[asset.Id.ToString()] = urlSigner.SignRelativeUrl(asset.Id, SignedUrlLifetime);
        }

        return Result.Success(new SignMediaUrlsResponse(urls, restricted));
    }
}
