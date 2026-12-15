using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Authorize;
using SharpNote.Application.OAuth.Grants;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/oauth")]
[Tags("OAuth")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class OAuthManagementController(ISender sender) : ControllerBase
{
    [HttpGet("authorize/context")]
    [ProducesResponseType<OAuthAuthorizationContextResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<OAuthAuthorizationContextResponse>> GetAuthorizationContext(
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery(Name = "response_type")] string? responseType,
        [FromQuery(Name = "scope")] string? scope,
        [FromQuery(Name = "state")] string? state,
        [FromQuery(Name = "code_challenge")] string? codeChallenge,
        [FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod,
        [FromQuery(Name = "resource")] string? resource,
        CancellationToken cancellationToken
    ) =>
        sender
            .Send(
                new PrepareOAuthAuthorizationQuery(
                    clientId,
                    redirectUri,
                    responseType,
                    scope,
                    state,
                    codeChallenge,
                    codeChallengeMethod,
                    resource
                ),
                cancellationToken
            )
            .ToActionResult(this);

    [HttpPost("authorize/approve")]
    [ProducesResponseType<ApproveOAuthAuthorizationResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<ApproveOAuthAuthorizationResponse>> ApproveAuthorization(
        ApproveOAuthAuthorizationRequest request,
        CancellationToken cancellationToken
    ) => sender.Send(new ApproveOAuthAuthorizationCommand(request), cancellationToken).ToActionResult(this);

    [HttpGet("grants")]
    [ProducesResponseType<IReadOnlyList<OAuthGrantResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<IReadOnlyList<OAuthGrantResponse>>> ListGrants(CancellationToken cancellationToken) =>
        sender.Send(new ListOAuthGrantsQuery(), cancellationToken).ToActionResult(this);

    [HttpDelete("grants/{familyId:guid}/history")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> DeleteGrantHistory(Guid familyId, CancellationToken cancellationToken) =>
        sender.Send(new DeleteOAuthGrantHistoryCommand(familyId), cancellationToken).ToActionResult(this);

    [HttpDelete("grants/{familyId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> RevokeGrant(Guid familyId, CancellationToken cancellationToken) =>
        sender.Send(new RevokeOAuthGrantCommand(familyId), cancellationToken).ToActionResult(this);
}
