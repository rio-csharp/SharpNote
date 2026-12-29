using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Grants;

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
