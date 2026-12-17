using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Vault;

namespace SharpNote.Application.Auth.Logout;

public sealed class LogoutCommandHandler(
    IUnitOfWork unitOfWork,
    IRefreshTokenService refreshTokens,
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

        // Idempotent: an unknown or already revoked token still ends in a successful logout.
        await refreshTokens.RevokeAsync(command.RefreshToken, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
