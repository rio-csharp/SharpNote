using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Host.Authentication;

internal sealed class HttpCurrentUserAccessor(IHttpContextAccessor httpContextAccessor) : ICurrentUserAccessor
{
    public Guid? UserId
        => Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirst(AuthClaims.Subject)?.Value, out var userId) ? userId : null;
}
