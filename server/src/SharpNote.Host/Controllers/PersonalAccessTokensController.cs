using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.PersonalAccessTokens;
using SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;
using SharpNote.Application.PersonalAccessTokens.ListPersonalAccessTokens;
using SharpNote.Application.PersonalAccessTokens.RevokePersonalAccessToken;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/tokens")]
[Tags("Tokens")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class PersonalAccessTokensController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PersonalAccessTokenResponse>>(StatusCodes.Status200OK)]
    public Task<ActionResult<IReadOnlyList<PersonalAccessTokenResponse>>> List(CancellationToken cancellationToken) =>
        sender.Send(new ListPersonalAccessTokensQuery(), cancellationToken).ToActionResult(this);

    [HttpPost]
    [ProducesResponseType<CreatePersonalAccessTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<CreatePersonalAccessTokenResponse>> Create(
        CreatePersonalAccessTokenRequest request,
        CancellationToken cancellationToken
    ) =>
        sender
            .Send(new CreatePersonalAccessTokenCommand(request.Name, request.Scope, request.ExpiresAtUtc), cancellationToken)
            .ToActionResult(this);

    [HttpDelete("{tokenId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Revoke(Guid tokenId, CancellationToken cancellationToken) =>
        sender.Send(new RevokePersonalAccessTokenCommand(tokenId), cancellationToken).ToActionResult(this);
}
