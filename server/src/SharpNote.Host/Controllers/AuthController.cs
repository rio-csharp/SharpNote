using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Application.Auth.Login;
using SharpNote.Application.Auth.Logout;
using SharpNote.Application.Auth.Profile;
using SharpNote.Application.Auth.RefreshSession;
using SharpNote.Application.Auth.Register;
using SharpNote.Application.Auth.Shared;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/auth")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class AuthController(ISender sender) : ControllerBase
{
    [HttpPost("register")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    [AllowAnonymous]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<AuthSessionResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new RegisterCommand(request.Email, request.UserName, request.Password, request.DisplayName), cancellationToken)
            .ToActionResult(this);

    [HttpPost("login")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    [AllowAnonymous]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<AuthSessionResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new LoginCommand(request.Identifier, request.Password), cancellationToken)
            .ToActionResult(this);

    [HttpPost("refresh")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    [AllowAnonymous]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<ActionResult<AuthSessionResponse>> Refresh(RefreshTokenRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new RefreshTokenCommand(request.RefreshToken), cancellationToken)
            .ToActionResult(this);

    [HttpPost("logout")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public Task<IActionResult> Logout(LogoutRequest request, CancellationToken cancellationToken)
        => sender
            .Send(new LogoutCommand(request.RefreshToken), cancellationToken)
            .ToActionResult(this);

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public Task<ActionResult<UserProfileResponse>> Me(CancellationToken cancellationToken)
        => sender
            .Send(new GetCurrentUserQuery(), cancellationToken)
            .ToActionResult(this);
}
