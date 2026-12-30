using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Sessions.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Sessions;

public sealed record SessionPolicy(SessionType Type, TimeSpan RefreshLifetime, TimeSpan? ReuseGrace);

public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAtUtc)
{
    public override string ToString() => $"IssuedRefreshToken(Value = ***, ExpiresAtUtc = {ExpiresAtUtc:O})";
}

public sealed record StartedSession(Guid SessionId, IssuedRefreshToken RefreshToken);

public enum SessionRotationStatus
{
    Rotated,
    Invalid,
    ReusedRevoked,
    ValidationFailed,
}

public sealed record SessionRotationResult(
    SessionRotationStatus Status,
    Guid? SessionId = null,
    Guid? UserId = null,
    IssuedRefreshToken? RefreshToken = null,
    Error? ValidationError = null
);

public interface ISessionService
{
    StartedSession StartSession(Guid userId, SessionPolicy policy);

    Task<SessionRotationResult> RotateAsync(
        string refreshToken,
        SessionPolicy policy,
        CancellationToken cancellationToken,
        Func<StoredSessionToken, CancellationToken, Task<Result>>? validate = null
    );

    Task<bool> RevokeByRefreshTokenAsync(
        string refreshToken,
        SessionType expectedType,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    );

    Task<bool> RevokeSessionForUserAsync(
        Guid sessionId,
        Guid userId,
        SessionType expectedType,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    );
}
