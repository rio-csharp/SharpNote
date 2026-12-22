using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Sessions;
using SharpNote.Application.Vault;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Logout;

public sealed class LogoutCommandHandler(
    ISessionService sessions,
    ICurrentUserAccessor currentUserAccessor,
    IUserVaultSessionStore vaultSessions
) : ICommandHandler<LogoutCommand, Result>
{
    public async Task<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (currentUserAccessor.UserId is { } userId)
        {
            vaultSessions.Clear(userId);
        }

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
