using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Authorize;

public sealed class ApproveOAuthAuthorizationCommandHandler(
    ICurrentUserService currentUser,
    IOAuthClientMetadataResolver clientResolver,
    IOAuthAuthorizationCodeStore codeStore,
    IOAuthTokenGenerator tokenGenerator,
    IOAuthSettings settings,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ApproveOAuthAuthorizationCommand, Result<ApproveOAuthAuthorizationResponse>>
{
    public async Task<Result<ApproveOAuthAuthorizationResponse>> Handle(
        ApproveOAuthAuthorizationCommand command,
        CancellationToken cancellationToken
    )
    {
        var user = await currentUser.RequireAsync(cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var req = command.Request;
        var validated = await OAuthAuthorizationValidator.ValidateAsync(
            req.ClientId,
            req.RedirectUri,
            req.ResponseType,
            req.Scope,
            req.CodeChallenge,
            req.CodeChallengeMethod,
            req.Resource,
            clientResolver,
            settings,
            cancellationToken
        );

        if (!validated.IsSuccess)
        {
            return validated.Error;
        }

        var (client, requestedScopes, resource) = validated.Value!;
        var redirectUri = req.RedirectUri.Trim();
        var issuer = settings.PublicBaseUrl.TrimEnd('/');

        if (!req.Approve)
        {
            var deniedUrl = OAuthAuthorizationValidator.BuildRedirectUrl(
                redirectUri,
                new Dictionary<string, string?>
                {
                    ["error"] = "access_denied",
                    ["error_description"] = "The user denied the authorization request.",
                    ["state"] = req.State,
                    ["iss"] = issuer,
                }
            );
            return Result.Success(new ApproveOAuthAuthorizationResponse(deniedUrl));
        }

        if (!OAuthScopeCatalog.TryNormalizeSelection(req.ApprovedScope, out var approvedScopes))
        {
            return OAuthErrors.InvalidScope("A valid approved scope selection is required.");
        }

        if (approvedScopes.Any(scope => !requestedScopes.Contains(scope, StringComparer.Ordinal)))
        {
            return OAuthErrors.InvalidScope("The approved scope selection exceeds the requested scopes.");
        }

        var nowUtc = timeProvider.GetUtcNow();
        var (plaintextCode, codeHash) = tokenGenerator.GenerateOpaqueToken();
        var authCode = OAuthAuthorizationCode.Create(
            codeHash,
            client.ClientId,
            client.ClientName,
            user.Value!.Id,
            redirectUri,
            string.Join(' ', approvedScopes),
            resource,
            req.CodeChallenge.Trim(),
            nowUtc,
            nowUtc + settings.AuthorizationCodeLifetime
        );

        codeStore.Add(authCode);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var approvedUrl = OAuthAuthorizationValidator.BuildRedirectUrl(
            redirectUri,
            new Dictionary<string, string?>
            {
                ["code"] = plaintextCode,
                ["state"] = req.State,
                ["iss"] = issuer,
            }
        );

        return Result.Success(new ApproveOAuthAuthorizationResponse(approvedUrl));
    }
}
