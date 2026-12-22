using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Sessions;
using SharpNote.Application.Sessions.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeSessionService : ISessionService
{
    public List<(Guid UserId, SessionPolicy Policy)> StartedFor { get; } = [];

    public List<(string Token, SessionType Type)> RevokedByToken { get; } = [];

    public List<(Guid SessionId, Guid UserId, SessionType Type)> RevokedById { get; } = [];

    public Guid NextSessionId { get; set; } = Guid.CreateVersion7();

    public SessionRotationResult RotateResult { get; set; } = new(SessionRotationStatus.Invalid);

    public StartedSession StartSession(Guid userId, SessionPolicy policy)
    {
        StartedFor.Add((userId, policy));
        var sessionId = NextSessionId;
        NextSessionId = Guid.CreateVersion7();
        return new StartedSession(
            sessionId,
            new IssuedRefreshToken($"refresh-{StartedFor.Count}", DateTimeOffset.UnixEpoch.Add(policy.RefreshLifetime))
        );
    }

    public Task<SessionRotationResult> RotateAsync(
        string refreshToken,
        SessionPolicy policy,
        CancellationToken cancellationToken,
        Func<StoredSessionToken, CancellationToken, Task<Result>>? validate = null
    ) => Task.FromResult(RotateResult);

    public Task<bool> RevokeByRefreshTokenAsync(
        string refreshToken,
        SessionType expectedType,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    )
    {
        RevokedByToken.Add((refreshToken, expectedType));
        return Task.FromResult(true);
    }

    public Task<bool> RevokeSessionForUserAsync(
        Guid sessionId,
        Guid userId,
        SessionType expectedType,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    )
    {
        RevokedById.Add((sessionId, userId, expectedType));
        return Task.FromResult(true);
    }
}

internal sealed class FakeRefreshTokenPolicy(int lifetimeDays = 30) : IRefreshTokenPolicy
{
    public int LifetimeDays => lifetimeDays;
}
