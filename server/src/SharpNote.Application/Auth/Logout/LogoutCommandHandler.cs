using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Logout;

public sealed class LogoutCommandHandler(ISessionService sessions) : ICommandHandler<LogoutCommand, Result>
{
    public async Task<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        await sessions.RevokeByRefreshTokenAsync(
            command.RefreshToken,
            SessionType.FirstParty,
            SessionRevocationReason.Logout,
            RefreshTokenRevocationReason.Logout,
            cancellationToken
        );

        return Result.Success();
    }
}
