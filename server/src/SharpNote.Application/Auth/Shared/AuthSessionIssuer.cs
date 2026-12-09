using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Shared;

internal sealed class AuthSessionIssuer(IAccessTokenGenerator accessTokens, IRefreshTokenService refreshTokens) : IAuthSessionIssuer
{
    public async Task<AuthSessionResponse> IssueAsync(User user, CancellationToken cancellationToken)
    {
        var accessToken = accessTokens.Generate(user);
        var refreshToken = await refreshTokens.StartSessionAsync(user.Id, cancellationToken);
        return AuthSessionResponse.From(user, accessToken, refreshToken);
    }

    public async Task<AuthSessionResponse> RotateAsync(User user, Guid familyId, CancellationToken cancellationToken)
    {
        var accessToken = accessTokens.Generate(user);
        var refreshToken = await refreshTokens.RotateSessionAsync(user.Id, familyId, cancellationToken);
        return AuthSessionResponse.From(user, accessToken, refreshToken);
    }
}
