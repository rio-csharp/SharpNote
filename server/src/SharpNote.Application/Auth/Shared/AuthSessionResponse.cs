using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Profile;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Shared;

public sealed record AuthSessionResponse(
    UserProfileResponse User,
    Guid SessionId,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc
)
{
    public static AuthSessionResponse From(User user, Guid sessionId, AccessToken accessToken, IssuedRefreshToken refreshToken) =>
        new(
            UserProfileResponse.From(user),
            sessionId,
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            refreshToken.Value,
            refreshToken.ExpiresAtUtc
        );

    public override string ToString() =>
        $"AuthSessionResponse(User = {User.UserName}, SessionId = {SessionId}, AccessToken = ***, RefreshToken = ***)";
}
