using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Auth.Register;
using SharpNote.Application.Common;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(ISender sender) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    public Task<Result<RegisterResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
        => sender.Send(
            new RegisterCommand(request.Email, request.UserName, request.Password, request.DisplayName),
            cancellationToken);
}
