using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.RefreshSession;

public sealed class RefreshTokenCommandHandler(IUserRepository users, IUnitOfWork unitOfWork, IAccessTokenGenerator accessTokens, IRefreshTokenService refreshTokens)
    : ICommandHandler<RefreshTokenCommand, Result<AuthSessionResponse>>
{
    public async Task<Result<AuthSessionResponse>> Handle(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        // Consume revokes immediately and issue only stages, so both share one transaction.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var consumption = await refreshTokens.ConsumeAsync(command.RefreshToken, cancellationToken);
        var user = consumption.UserId is { } userId
            ? await users.FindByIdAsync(userId, cancellationToken)
            : null;

        if (user is null || consumption.FamilyId is not { } familyId)
        {
            // A replay or deleted-user consumption may have modified token state; commit it even though this request fails.
            if (consumption.FamilyRevoked || consumption.UserId is not null)
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return Result.Failure<AuthSessionResponse>(AuthErrors.InvalidRefreshToken);
        }

        var accessToken = accessTokens.Generate(user);
        var refreshToken = await refreshTokens.RotateSessionAsync(user.Id, familyId, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(AuthSessionResponse.From(user, accessToken, refreshToken));
    }
}
