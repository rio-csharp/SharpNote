using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Auth;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.PersonalAccessTokens.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Authentication;

internal sealed class PersonalAccessTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IPersonalAccessTokenAuthenticator authenticator,
    IOAuthSettings oauthSettings,
    IProblemResponseWriter problemWriter
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderNames.Authorization, out var authorizationValues))
        {
            return AuthenticateResult.NoResult();
        }

        var header = authorizationValues.ToString();
        if (!header.StartsWith(McpAuthenticationDefaults.BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var token = header[McpAuthenticationDefaults.BearerPrefix.Length..].Trim();
        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var authenticated = await authenticator.AuthenticateAsync(token, Context.RequestAborted);
        if (authenticated is null)
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var claims = new List<Claim>
        {
            new(AuthClaims.Subject, authenticated.UserId.ToString()),
            new(AuthClaims.TokenId, authenticated.TokenId.ToString()),
            new(AuthClaims.Scope, AuthClaims.McpReadScope),
        };

        if (authenticated.Scope.Grants(PersonalAccessTokenScope.Write))
        {
            claims.Add(new Claim(AuthClaims.Scope, AuthClaims.McpWriteScope));
        }

        if (authenticated.Scope.Grants(PersonalAccessTokenScope.Manage))
        {
            claims.Add(new Claim(AuthClaims.Scope, AuthClaims.McpManageScope));
        }

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers[HeaderNames.WWWAuthenticate] = McpAuthenticationDefaults.ProtectedResourceAuthenticateHeader(
            oauthSettings.PublicBaseUrl
        );
        var hasHeader = Request.Headers.ContainsKey(HeaderNames.Authorization);
        var code = hasHeader ? "invalid_token" : "missing_token";
        await problemWriter.WriteAsync(Context, ApiProblemDetails.ForUnauthorized(code, Context));
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        problemWriter.WriteAsync(Context, ApiProblemDetails.ForStatusCode(StatusCodes.Status403Forbidden, Context));
}
