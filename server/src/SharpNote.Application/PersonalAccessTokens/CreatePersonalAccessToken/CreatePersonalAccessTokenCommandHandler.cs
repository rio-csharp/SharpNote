using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.PersonalAccessTokens.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;

public sealed class CreatePersonalAccessTokenCommandHandler(
    ICurrentUserService currentUser,
    IPersonalAccessTokenRepository tokens,
    IPersonalAccessTokenHasher hasher,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<CreatePersonalAccessTokenCommand, Result<CreatePersonalAccessTokenResponse>>
{
    public const int MaxActiveTokensPerUser = 50;

    public async Task<Result<CreatePersonalAccessTokenResponse>> Handle(
        CreatePersonalAccessTokenCommand command,
        CancellationToken cancellationToken
    )
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        if (!Enum.IsDefined(command.Scope))
        {
            return PersonalAccessTokenErrors.InvalidScope;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await tokens.AcquireUserLockAsync(user.Value!.Id, cancellationToken);

        var nowUtc = timeProvider.GetUtcNow();
        if (command.ExpiresAtUtc is not null && command.ExpiresAtUtc.Value <= nowUtc)
        {
            return PersonalAccessTokenErrors.InvalidExpiration;
        }

        var activeCount = await tokens.CountActiveByUserAsync(user.Value.Id, nowUtc, cancellationToken);
        if (activeCount >= MaxActiveTokensPerUser)
        {
            return PersonalAccessTokenErrors.LimitReached;
        }

        var (plaintext, prefix, hash) = hasher.Generate();
        var token = PersonalAccessToken.Create(user.Value.Id, command.Name, prefix, hash, command.Scope, nowUtc, command.ExpiresAtUtc);

        tokens.Add(token);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new CreatePersonalAccessTokenResponse(PersonalAccessTokenResponse.From(token), plaintext));
    }
}
