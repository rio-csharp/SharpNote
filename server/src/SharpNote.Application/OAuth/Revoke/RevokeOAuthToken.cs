using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Revoke;

public sealed record RevokeOAuthTokenCommand(string? Token) : ICommand<Result>;

public sealed class RevokeOAuthTokenCommandHandler(ISessionService sessions) : ICommandHandler<RevokeOAuthTokenCommand, Result>
{
    public async Task<Result> Handle(RevokeOAuthTokenCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Token))
        {
            return Result.Success();
        }

        await sessions.RevokeByRefreshTokenAsync(
            command.Token.Trim(),
            SessionType.OAuth,
            SessionRevocationReason.GrantRevoked,
            RefreshTokenRevocationReason.GrantRevoked,
            cancellationToken
        );

        return Result.Success();
    }
}
