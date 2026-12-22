using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Grants;

public sealed record OAuthGrantResponse(
    Guid SessionId,
    string ClientId,
    string ClientName,
    IReadOnlyList<string> Scopes,
    string Resource,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc
);

public sealed record ListOAuthGrantsQuery : IQuery<Result<IReadOnlyList<OAuthGrantResponse>>>;

public sealed record RevokeOAuthGrantCommand(Guid SessionId) : ICommand<Result>;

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

public sealed class RevokeOAuthGrantCommandHandler(ICurrentUserService currentUser, ISessionService sessions)
    : ICommandHandler<RevokeOAuthGrantCommand, Result>
{
    public async Task<Result> Handle(RevokeOAuthGrantCommand command, CancellationToken cancellationToken)
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var revoked = await sessions.RevokeSessionForUserAsync(
            command.SessionId,
            user.Value!.Id,
            SessionType.OAuth,
            SessionRevocationReason.GrantRevoked,
            RefreshTokenRevocationReason.GrantRevoked,
            cancellationToken
        );

        return revoked ? Result.Success() : OAuthErrors.GrantNotFound;
    }
}
