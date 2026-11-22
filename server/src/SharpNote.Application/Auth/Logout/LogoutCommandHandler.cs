using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.Logout;

public sealed class LogoutCommandHandler(IUnitOfWork unitOfWork, IRefreshTokenService refreshTokens)
    : ICommandHandler<LogoutCommand, Result>
{
    public async Task<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        // Idempotent: an unknown or already revoked token still ends in a successful logout.
        await refreshTokens.RevokeAsync(command.RefreshToken, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
