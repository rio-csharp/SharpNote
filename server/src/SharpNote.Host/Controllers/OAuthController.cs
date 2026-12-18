using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.OAuth.RegisterClient;
using SharpNote.Application.OAuth.Revoke;
using SharpNote.Application.OAuth.Token;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class OAuthController(ISender sender, IOAuthSettings settings) : ControllerBase
{
    [HttpGet("/.well-known/oauth-protected-resource")]
    [HttpGet("/.well-known/oauth-protected-resource/mcp")]
    public IActionResult ProtectedResourceMetadata() =>
        Ok(
            new
            {
                resource = settings.McpResourceUri,
                authorization_servers = new[] { settings.PublicBaseUrl },
                scopes_supported = OAuthScopeCatalog.SupportedScopes,
                bearer_methods_supported = new[] { "header" },
            }
        );

    [HttpGet("/.well-known/oauth-authorization-server")]
    public IActionResult AuthorizationServerMetadata() =>
        Ok(
            new
            {
                issuer = settings.PublicBaseUrl,
                authorization_endpoint = $"{settings.PublicBaseUrl}/oauth/authorize",
                token_endpoint = $"{settings.PublicBaseUrl}/oauth/token",
                registration_endpoint = $"{settings.PublicBaseUrl}/oauth/register",
                revocation_endpoint = $"{settings.PublicBaseUrl}/oauth/revoke",
                response_types_supported = new[] { "code" },
                grant_types_supported = new[] { "authorization_code", "refresh_token" },
                code_challenge_methods_supported = new[] { "S256" },
                token_endpoint_auth_methods_supported = new[] { "none" },
                scopes_supported = OAuthScopeCatalog.SupportedScopes,
                authorization_response_iss_parameter_supported = true,
                client_id_metadata_document_supported = true,
            }
        );

    [HttpPost("/oauth/register")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> Register([FromBody] RegisterOAuthClientRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new RegisterOAuthClientCommand(request), cancellationToken);
        if (!result.IsSuccess)
        {
            return BadRequest(new { error = result.Error!.Code, error_description = result.Error.Message });
        }

        return StatusCode(StatusCodes.Status201Created, result.Value);
    }

    [HttpGet("/oauth/authorize")]
    public IActionResult Authorize()
    {
        // On a shared origin, route /oauth/authorize to the backend and /connect/authorize to the SPA to avoid a redirect loop.
        var target = $"{settings.WebBaseUrl}/connect/authorize{Request.QueryString}";
        return Redirect(target);
    }

    [HttpPost("/oauth/token")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Token(
        [FromForm(Name = "grant_type")] string? grantType,
        [FromForm(Name = "code")] string? code,
        [FromForm(Name = "redirect_uri")] string? redirectUri,
        [FromForm(Name = "client_id")] string? clientId,
        [FromForm(Name = "code_verifier")] string? codeVerifier,
        [FromForm(Name = "refresh_token")] string? refreshToken,
        [FromForm(Name = "resource")] string? resource,
        CancellationToken cancellationToken
    )
    {
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[HeaderNames.Pragma] = "no-cache";

        var result = await sender.Send(
            new ExchangeOAuthTokenCommand(grantType, code, redirectUri, clientId, codeVerifier, refreshToken, resource),
            cancellationToken
        );

        if (!result.IsSuccess)
        {
            return BadRequest(new { error = result.Error!.Code, error_description = result.Error.Message });
        }

        return Ok(result.Value);
    }

    [HttpPost("/oauth/revoke")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Revoke([FromForm(Name = "token")] string? token, CancellationToken cancellationToken)
    {
        await sender.Send(new RevokeOAuthTokenCommand(token), cancellationToken);
        return Ok();
    }
}
