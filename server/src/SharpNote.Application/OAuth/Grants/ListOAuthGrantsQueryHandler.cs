using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;

namespace SharpNote.Application.OAuth.Grants;

public sealed class ListOAuthGrantsQueryHandler(ICurrentUserService currentUser, IOAuthGrantStore grantStore, TimeProvider timeProvider)
    : IQueryHandler<ListOAuthGrantsQuery, Result<IReadOnlyList<OAuthGrantResponse>>>
{
    public async Task<Result<IReadOnlyList<OAuthGrantResponse>>> Handle(ListOAuthGrantsQuery query, CancellationToken cancellationToken)
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var activeGrants = await grantStore.ListActiveByUserAsync(user.Value!.Id, timeProvider.GetUtcNow(), cancellationToken);
        IReadOnlyList<OAuthGrantResponse> grants = activeGrants
            .Select(g => new OAuthGrantResponse(
                g.SessionId,
                g.ClientId,
                g.ClientName,
                OAuthScopeCatalog.Split(g.Scope),
                g.Resource,
                g.CreatedAtUtc,
                g.ExpiresAtUtc
            ))
            .ToArray();

        return Result.Success(grants);
    }
}
