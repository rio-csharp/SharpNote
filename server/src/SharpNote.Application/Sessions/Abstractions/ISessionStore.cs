using SharpNote.Domain.Identity;

namespace SharpNote.Application.Sessions.Abstractions;

public sealed record StoredSessionToken(
    Guid SessionId,
    Guid UserId,
    SessionType SessionType,
    DateTimeOffset SessionExpiresAtUtc,
    DateTimeOffset? SessionRevokedAtUtc,
    Guid TokenId,
    DateTimeOffset TokenExpiresAtUtc,
    DateTimeOffset? TokenRevokedAtUtc,
    RefreshTokenRevocationReason? TokenRevokedReason
);

public interface ISessionStore
{
    void AddSession(UserSession session);

    void AddRefreshToken(RefreshToken token);

    Task<StoredSessionToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task AcquireSessionLockAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<bool> TryMarkTokenRotatedAsync(Guid tokenId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task UpdateSessionRefreshAsync(
        Guid sessionId,
        DateTimeOffset refreshedAtUtc,
        DateTimeOffset expiresAtUtc,
        CancellationToken cancellationToken
    );

    Task<bool> RevokeSessionAsync(
        Guid sessionId,
        DateTimeOffset nowUtc,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    );

    Task<bool> RevokeSessionForUserAsync(
        Guid sessionId,
        Guid userId,
        SessionType expectedType,
        DateTimeOffset nowUtc,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    );
}
