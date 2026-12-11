using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.PersonalAccessTokens.Abstractions;

namespace SharpNote.Application.PersonalAccessTokens.RevokePersonalAccessToken;

public sealed class RevokePersonalAccessTokenCommandHandler(
    ICurrentUserService currentUser,
    IPersonalAccessTokenRepository tokens,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RevokePersonalAccessTokenCommand, Result>
{
    public async Task<Result> Handle(RevokePersonalAccessTokenCommand command, CancellationToken cancellationToken)
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var token = await tokens.FindByIdForUserAsync(command.TokenId, user.Value!.Id, cancellationToken);
        if (token is null)
        {
            return PersonalAccessTokenErrors.NotFound;
        }

        if (token.RevokedAtUtc is null)
        {
            token.Revoke(timeProvider.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
