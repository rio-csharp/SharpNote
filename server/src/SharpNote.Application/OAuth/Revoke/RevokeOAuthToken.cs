using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;

namespace SharpNote.Application.OAuth.Revoke;

public sealed record RevokeOAuthTokenCommand(string? Token) : ICommand<Result>;

public sealed class RevokeOAuthTokenCommandHandler(
    IOAuthRefreshTokenStore refreshTokenStore,
    IOAuthTokenGenerator tokenGenerator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RevokeOAuthTokenCommand, Result>
{
    public async Task<Result> Handle(RevokeOAuthTokenCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Token))
        {
            return Result.Success();
        }

        var tokenHash = tokenGenerator.TryComputeOpaqueTokenHash(command.Token.Trim());
        if (tokenHash is null)
        {
            return Result.Success();
        }

        var existing = await refreshTokenStore.FindByHashAsync(tokenHash, cancellationToken);
        if (existing is not null)
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
            await refreshTokenStore.AcquireFamilyLockAsync(existing.FamilyId, cancellationToken);
            await refreshTokenStore.RevokeFamilyAsync(existing.FamilyId, timeProvider.GetUtcNow(), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result.Success();
    }
}
