using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Sessions.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Auth;

internal sealed class SessionStore(SharpNoteDbContext dbContext) : ISessionStore, IExpiredRefreshTokenCleaner
{
    public void AddSession(UserSession session) => dbContext.UserSessions.Add(session);

    public void AddRefreshToken(RefreshToken token) => dbContext.RefreshTokens.Add(token);

    public Task<StoredSessionToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        (
            from token in dbContext.RefreshTokens.AsNoTracking()
            join session in dbContext.UserSessions.AsNoTracking() on token.SessionId equals session.Id
            where token.TokenHash == tokenHash
            select new StoredSessionToken(
                session.Id,
                session.UserId,
                session.Type,
                session.ExpiresAtUtc,
                session.RevokedAtUtc,
                token.Id,
                token.ExpiresAtUtc,
                token.RevokedAtUtc,
                token.RevokedReason
            )
        ).SingleOrDefaultAsync(cancellationToken);

    public Task AcquireSessionLockAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var lockKey = ComputeLockKey($"session:{sessionId:N}");
        return dbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);
    }

    public async Task<bool> TryMarkTokenRotatedAsync(Guid tokenId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var affected = await dbContext
            .RefreshTokens.Where(token => token.Id == tokenId && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(token => token.RevokedAtUtc, nowUtc)
                        .SetProperty(token => token.RevokedReason, RefreshTokenRevocationReason.Rotated),
                cancellationToken
            );

        return affected == 1;
    }

    public Task UpdateSessionRefreshAsync(
        Guid sessionId,
        DateTimeOffset refreshedAtUtc,
        DateTimeOffset expiresAtUtc,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .UserSessions.Where(session => session.Id == sessionId)
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(session => session.LastRefreshedAtUtc, refreshedAtUtc)
                        .SetProperty(session => session.ExpiresAtUtc, expiresAtUtc),
                cancellationToken
            );

    public async Task<bool> RevokeSessionAsync(
        Guid sessionId,
        DateTimeOffset nowUtc,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    )
    {
        await dbContext
            .RefreshTokens.Where(token => token.SessionId == sessionId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                update => update.SetProperty(token => token.RevokedAtUtc, nowUtc).SetProperty(token => token.RevokedReason, tokenReason),
                cancellationToken
            );

        var affected = await dbContext
            .UserSessions.Where(session => session.Id == sessionId && session.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(session => session.RevokedAtUtc, nowUtc)
                        .SetProperty(session => session.RevokedReason, sessionReason),
                cancellationToken
            );

        return affected == 1;
    }

    public async Task<bool> RevokeSessionForUserAsync(
        Guid sessionId,
        Guid userId,
        SessionType expectedType,
        DateTimeOffset nowUtc,
        SessionRevocationReason sessionReason,
        RefreshTokenRevocationReason tokenReason,
        CancellationToken cancellationToken
    )
    {
        var matches = await dbContext.UserSessions.AnyAsync(
            session => session.Id == sessionId && session.UserId == userId && session.Type == expectedType && session.RevokedAtUtc == null,
            cancellationToken
        );
        if (!matches)
        {
            return false;
        }

        return await RevokeSessionAsync(sessionId, nowUtc, sessionReason, tokenReason, cancellationToken);
    }

    public Task<int> DeleteExpiredAsync(DateTimeOffset nowUtc, int batchSize, CancellationToken cancellationToken) =>
        dbContext
            .RefreshTokens.Where(candidate => candidate.ExpiresAtUtc <= nowUtc)
            .OrderBy(candidate => candidate.ExpiresAtUtc)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);

    private static long ComputeLockKey(string value)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(value), hash);
        return BitConverter.ToInt64(hash);
    }
}
