using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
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

public sealed class SessionService(ISessionStore store, IRefreshTokenHasher hasher, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : ISessionService
{
    public StartedSession StartSession(Guid userId, SessionPolicy policy)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var expiresAtUtc = nowUtc + policy.RefreshLifetime;
        var session = UserSession.Create(userId, policy.Type, nowUtc, expiresAtUtc);
        var (plaintext, hash) = hasher.Generate();
        var refreshToken = RefreshToken.Create(session.Id, hash, nowUtc, expiresAtUtc);

        store.AddSession(session);
        store.AddRefreshToken(refreshToken);

        return new StartedSession(session.Id, new IssuedRefreshToken(plaintext, expiresAtUtc));
    }

    public async Task<SessionRotationResult> RotateAsync(
        string refreshToken,
        SessionPolicy policy,
        CancellationToken cancellationToken,
        Func<StoredSessionToken, CancellationToken, Task<Result>>? validate = null
    )
    {
        var hash = hasher.TryComputeHash(refreshToken);
        if (hash is null)
        {
            return new SessionRotationResult(SessionRotationStatus.Invalid);
        }

        var initial = await store.FindByTokenHashAsync(hash, cancellationToken);
        if (initial is null || initial.SessionType != policy.Type)
        {
            return new SessionRotationResult(SessionRotationStatus.Invalid);
        }

        await store.AcquireSessionLockAsync(initial.SessionId, cancellationToken);

        var stored = await store.FindByTokenHashAsync(hash, cancellationToken);
        if (stored is null || stored.SessionType != policy.Type)
        {
            return new SessionRotationResult(SessionRotationStatus.Invalid);
        }

        var nowUtc = timeProvider.GetUtcNow();
        if (stored.SessionRevokedAtUtc is not null || nowUtc >= stored.SessionExpiresAtUtc)
        {
            return new SessionRotationResult(SessionRotationStatus.Invalid);
        }

        if (validate is not null)
        {
            var validation = await validate(stored, cancellationToken);
            if (!validation.IsSuccess)
            {
                return new SessionRotationResult(SessionRotationStatus.ValidationFailed, ValidationError: validation.Error);
            }
        }

        if (nowUtc >= stored.TokenExpiresAtUtc)
        {
            return new SessionRotationResult(SessionRotationStatus.Invalid);
        }

        if (stored.TokenRevokedReason is RefreshTokenRevocationReason.Rotated && stored.TokenRevokedAtUtc is { } rotatedAtUtc)
        {
            if (policy.ReuseGrace is { } grace && nowUtc - rotatedAtUtc <= grace)
            {
                return new SessionRotationResult(SessionRotationStatus.Invalid);
            }

            await store.RevokeSessionAsync(
                stored.SessionId,
                nowUtc,
                SessionRevocationReason.Compromised,
                RefreshTokenRevocationReason.Compromised,
                cancellationToken
            );
            return new SessionRotationResult(SessionRotationStatus.ReusedRevoked);
        }

        if (stored.TokenRevokedAtUtc is not null)
        {
            return new SessionRotationResult(SessionRotationStatus.Invalid);
        }

        var marked = await store.TryMarkTokenRotatedAsync(stored.TokenId, nowUtc, cancellationToken);
        if (!marked)
        {
            return new SessionRotationResult(SessionRotationStatus.Invalid);
        }

        var expiresAtUtc = nowUtc + policy.RefreshLifetime;
        var (plaintext, nextHash) = hasher.Generate();
        await store.UpdateSessionRefreshAsync(stored.SessionId, nowUtc, expiresAtUtc, cancellationToken);
        store.AddRefreshToken(RefreshToken.Create(stored.SessionId, nextHash, nowUtc, expiresAtUtc));

        return new SessionRotationResult(
            SessionRotationStatus.Rotated,
            stored.SessionId,
            stored.UserId,
            new IssuedRefreshToken(plaintext, expiresAtUtc)
        );
    }

    public async Task<bool> RevokeByRefreshTokenAsync(
        string refreshToken,
        SessionType expectedType,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    )
    {
        var hash = hasher.TryComputeHash(refreshToken);
        if (hash is null)
        {
            return false;
        }

        var initial = await store.FindByTokenHashAsync(hash, cancellationToken);
        if (initial is null || initial.SessionType != expectedType)
        {
            return false;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await store.AcquireSessionLockAsync(initial.SessionId, cancellationToken);

        var revoked = await store.RevokeSessionAsync(
            initial.SessionId,
            timeProvider.GetUtcNow(),
            sessionReason,
            tokenReason,
            cancellationToken
        );
        await transaction.CommitAsync(cancellationToken);
        return revoked;
    }

    public async Task<bool> RevokeSessionForUserAsync(
        Guid sessionId,
        Guid userId,
        SessionType expectedType,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await store.AcquireSessionLockAsync(sessionId, cancellationToken);

        var revoked = await store.RevokeSessionForUserAsync(
            sessionId,
            userId,
            expectedType,
            timeProvider.GetUtcNow(),
            sessionReason,
            tokenReason,
            cancellationToken
        );
        await transaction.CommitAsync(cancellationToken);
        return revoked;
    }
}
