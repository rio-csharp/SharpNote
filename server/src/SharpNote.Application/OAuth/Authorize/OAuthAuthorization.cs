using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Authorize;

public sealed record OAuthAuthorizationContextResponse(
    string ClientId,
    string ClientName,
    string RedirectUri,
    IReadOnlyList<string> Scopes,
    string Resource,
    string? State,
    bool HasActiveGrant
);

public sealed record PrepareOAuthAuthorizationQuery(
    string? ClientId,
    string? RedirectUri,
    string? ResponseType,
    string? Scope,
    string? State,
    string? CodeChallenge,
    string? CodeChallengeMethod,
    string? Resource
) : IQuery<Result<OAuthAuthorizationContextResponse>>;

public sealed record ApproveOAuthAuthorizationRequest(
    string ClientId,
    string RedirectUri,
    string ResponseType,
    string? Scope,
    string? State,
    string CodeChallenge,
    string CodeChallengeMethod,
    string? Resource,
    bool Approve,
    string? ApprovedScope = null
);

public sealed record ApproveOAuthAuthorizationResponse(string RedirectUrl);

public sealed record ApproveOAuthAuthorizationCommand(ApproveOAuthAuthorizationRequest Request)
    : ICommand<Result<ApproveOAuthAuthorizationResponse>>;

internal static class OAuthAuthorizationValidator
{
    public static async Task<Result<(ResolvedOAuthClient Client, IReadOnlyList<string> Scopes, string Resource)>> ValidateAsync(
        string? clientId,
        string? redirectUri,
        string? responseType,
        string? scope,
        string? codeChallenge,
        string? codeChallengeMethod,
        string? resource,
        IOAuthClientMetadataResolver clientResolver,
        IOAuthSettings settings,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(clientId) || clientId.Length > OAuthAuthorizationCode.MaxClientIdLength)
        {
            return OAuthErrors.InvalidRequest("A valid client_id is required.");
        }

        if (!string.Equals(responseType, "code", StringComparison.Ordinal))
        {
            return OAuthErrors.InvalidRequest("Only response_type=code is supported.");
        }

        if (string.IsNullOrWhiteSpace(redirectUri) || !OAuthRedirectUriValidator.IsValid(redirectUri))
        {
            return OAuthErrors.InvalidRequest("A valid redirect_uri is required.");
        }

        if (
            string.IsNullOrWhiteSpace(codeChallenge)
            || codeChallenge.Length is < 43 or > OAuthAuthorizationCode.MaxCodeChallengeLength
            || !string.Equals(codeChallengeMethod, "S256", StringComparison.Ordinal)
        )
        {
            return OAuthErrors.InvalidRequest("PKCE with code_challenge_method=S256 is required.");
        }

        var client = await clientResolver.ResolveAsync(clientId.Trim(), cancellationToken);
        if (client is null)
        {
            return OAuthErrors.InvalidClient("The OAuth client could not be resolved.");
        }

        var trimmedRedirect = redirectUri.Trim();
        if (
            !client.RedirectUris.Contains(trimmedRedirect, StringComparer.Ordinal)
            && !(
                client.AllowsLoopbackPortVariation
                && client.RedirectUris.Any(registered => OAuthRedirectUriValidator.IsNativeLoopbackMatch(registered, trimmedRedirect))
            )
        )
        {
            return OAuthErrors.InvalidRequest("The redirect_uri is not registered for this client.");
        }

        if (!OAuthScopeCatalog.TryNormalizeRequest(scope, out var scopes))
        {
            return OAuthErrors.InvalidScope("One or more requested scopes are not supported.");
        }

        if (!OAuthResourceValidator.TryNormalize(resource, settings, out var normalizedResource))
        {
            return OAuthErrors.InvalidRequest("The requested resource does not match this MCP server.");
        }

        return Result.Success((client, scopes, normalizedResource));
    }

    public static string BuildRedirectUrl(string redirectUri, IDictionary<string, string?> parameters)
    {
        var separator = redirectUri.Contains('?') ? '&' : '?';
        var query = string.Join(
            '&',
            parameters
                .Where(pair => !string.IsNullOrEmpty(pair.Value))
                .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}")
        );

        return string.IsNullOrEmpty(query) ? redirectUri : $"{redirectUri}{separator}{query}";
    }
}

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
