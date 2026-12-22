using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.PersonalAccessTokens.Abstractions;

namespace SharpNote.Application.PersonalAccessTokens.RevokePersonalAccessToken;

public sealed class RevokePersonalAccessTokenCommandHandler(ICurrentUserService currentUser, IPersonalAccessTokenRepository tokens)
    : ICommandHandler<RevokePersonalAccessTokenCommand, Result>
{
    public async Task<Result> Handle(RevokePersonalAccessTokenCommand command, CancellationToken cancellationToken)
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var deleted = await tokens.DeleteByIdForUserAsync(command.TokenId, user.Value!.Id, cancellationToken);
        return deleted ? Result.Success() : PersonalAccessTokenErrors.NotFound;
    }
}
