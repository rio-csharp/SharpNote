using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;

namespace SharpNote.Application.OAuth.Authorize;

public sealed class PrepareOAuthAuthorizationQueryHandler(
    ICurrentUserService currentUser,
    IOAuthClientMetadataResolver clientResolver,
    IOAuthGrantStore grantStore,
    IOAuthSettings settings,
    TimeProvider timeProvider
) : IQueryHandler<PrepareOAuthAuthorizationQuery, Result<OAuthAuthorizationContextResponse>>
{
    public async Task<Result<OAuthAuthorizationContextResponse>> Handle(
        PrepareOAuthAuthorizationQuery query,
        CancellationToken cancellationToken
    )
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var validated = await OAuthAuthorizationValidator.ValidateAsync(
            query.ClientId,
            query.RedirectUri,
            query.ResponseType,
            query.Scope,
            query.CodeChallenge,
            query.CodeChallengeMethod,
            query.Resource,
            clientResolver,
            settings,
            cancellationToken
        );

        if (!validated.IsSuccess)
        {
            return validated.Error;
        }

        var (client, scopes, resource) = validated.Value!;
        var hasActiveGrant = await grantStore.HasActiveGrantAsync(
            user.Value!.Id,
            client.ClientId,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        return Result.Success(
            new OAuthAuthorizationContextResponse(
                client.ClientId,
                client.ClientName,
                query.RedirectUri!.Trim(),
                scopes,
                resource,
                query.State,
                hasActiveGrant
            )
        );
    }
}
