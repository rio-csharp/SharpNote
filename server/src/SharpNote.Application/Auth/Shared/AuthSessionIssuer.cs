using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Shared;

public static class FirstPartySessionPolicy
{
    public static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    public static SessionPolicy Create(IRefreshTokenPolicy policy) =>
        new(SessionType.FirstParty, TimeSpan.FromDays(policy.LifetimeDays), ReuseGrace);
}

internal sealed class AuthSessionIssuer(IAccessTokenGenerator accessTokens, ISessionService sessions, IRefreshTokenPolicy policy)
    : IAuthSessionIssuer
{
    public AuthSessionResponse Issue(User user)
    {
        var started = sessions.StartSession(user.Id, FirstPartySessionPolicy.Create(policy));
        var accessToken = accessTokens.Generate(user, started.SessionId);
        return AuthSessionResponse.From(user, started.SessionId, accessToken, started.RefreshToken);
    }
}
