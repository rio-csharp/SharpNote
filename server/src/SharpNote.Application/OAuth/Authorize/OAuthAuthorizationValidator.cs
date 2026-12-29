using SharpNote.Application.Common;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Authorize;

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
