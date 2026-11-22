using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Login;
using SharpNote.Application.Auth.Logout;
using SharpNote.Application.Auth.Profile;
using SharpNote.Application.Auth.RefreshToken;
using SharpNote.Application.Auth.Register;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(ISender sender) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    public Task<Result<AuthSessionResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
        => sender.Send(
            new RegisterCommand(request.Email, request.UserName, request.Password, request.DisplayName),
            cancellationToken);

    [HttpPost("login")]
    [AllowAnonymous]
    public Task<Result<AuthSessionResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
        => sender.Send(new LoginCommand(request.Identifier, request.Password), cancellationToken);

    [HttpPost("refresh")]
    [AllowAnonymous]
    public Task<Result<AuthSessionResponse>> Refresh(RefreshTokenRequest request, CancellationToken cancellationToken)
        => sender.Send(new RefreshTokenCommand(request.RefreshToken), cancellationToken);

    [HttpPost("logout")]
    [AllowAnonymous]
    public Task<Result> Logout(LogoutRequest request, CancellationToken cancellationToken)
        => sender.Send(new LogoutCommand(request.RefreshToken), cancellationToken);

    [HttpGet("me")]
    [Authorize]
    public Task<Result<UserProfileResponse>> Me(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst(AuthClaims.Subject)?.Value, out var userId))
        {
            return Task.FromResult(Result.Failure<UserProfileResponse>(AuthErrors.InvalidToken));
        }

        return sender.Send(new GetCurrentUserQuery(userId), cancellationToken);
    }
}
