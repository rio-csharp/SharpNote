using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Sessions;

namespace SharpNote.Application.Auth.RefreshSession;

public sealed class RefreshTokenCommandHandler(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ISessionService sessions,
    IRefreshTokenPolicy policy,
    IAccessTokenGenerator accessTokens
) : ICommandHandler<RefreshTokenCommand, Result<AuthSessionResponse>>
{
    public async Task<Result<AuthSessionResponse>> Handle(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var rotation = await sessions.RotateAsync(command.RefreshToken, FirstPartySessionPolicy.Create(policy), cancellationToken);

        if (rotation.Status == SessionRotationStatus.ReusedRevoked)
        {
            await transaction.CommitAsync(cancellationToken);
            return AuthErrors.InvalidRefreshToken;
        }

        if (
            rotation.Status != SessionRotationStatus.Rotated
            || rotation.UserId is not { } userId
            || rotation.SessionId is not { } sessionId
            || rotation.RefreshToken is null
        )
        {
            return AuthErrors.InvalidRefreshToken;
        }

        var user = await users.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return AuthErrors.InvalidRefreshToken;
        }

        var accessToken = accessTokens.Generate(user, sessionId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(AuthSessionResponse.From(user, sessionId, accessToken, rotation.RefreshToken));
    }
}
