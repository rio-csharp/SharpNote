using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.Sessions.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class OAuthClientStore(SharpNoteDbContext dbContext) : IOAuthClientStore
{
    public void Add(OAuthClient client) => dbContext.OAuthClients.Add(client);

    public Task<OAuthClient?> FindByClientIdAsync(string clientId, CancellationToken cancellationToken) =>
        dbContext.OAuthClients.AsNoTracking().SingleOrDefaultAsync(c => c.ClientId == clientId, cancellationToken);
}

internal sealed class OAuthAuthorizationCodeStore(SharpNoteDbContext dbContext) : IOAuthAuthorizationCodeStore
{
    public void Add(OAuthAuthorizationCode code) => dbContext.OAuthAuthorizationCodes.Add(code);

    public Task<OAuthAuthorizationCode?> FindByHashAsync(string codeHash, CancellationToken cancellationToken) =>
        dbContext.OAuthAuthorizationCodes.AsNoTracking().SingleOrDefaultAsync(c => c.CodeHash == codeHash, cancellationToken);

    public async Task<bool> TryConsumeAsync(Guid codeId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var affected = await dbContext
            .OAuthAuthorizationCodes.Where(c => c.Id == codeId && c.ConsumedAtUtc == null && c.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, nowUtc), cancellationToken);

        return affected == 1;
    }
}

internal sealed class OAuthGrantStore(SharpNoteDbContext dbContext, ISessionStore sessions) : IOAuthGrantStore
{
    public void Add(OAuthGrant grant) => dbContext.OAuthGrants.Add(grant);

    public Task<OAuthGrant?> FindBySessionIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        dbContext.OAuthGrants.AsNoTracking().SingleOrDefaultAsync(g => g.SessionId == sessionId, cancellationToken);

    public Task AcquireUserClientLockAsync(Guid userId, string clientId, CancellationToken cancellationToken)
    {
        var lockKey = ComputeLockKey($"oauth_grant:{userId:N}:{clientId}");
        return dbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);
    }

    public Task<bool> HasActiveGrantAsync(Guid userId, string clientId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        (
            from grant in dbContext.OAuthGrants.AsNoTracking()
            join session in dbContext.UserSessions.AsNoTracking() on grant.SessionId equals session.Id
            where
                session.UserId == userId
                && session.Type == SessionType.OAuth
                && grant.ClientId == clientId
                && session.RevokedAtUtc == null
                && session.ExpiresAtUtc > nowUtc
            select grant.SessionId
        ).AnyAsync(cancellationToken);

    public async Task<int> ReplaceActiveGrantsAsync(
        Guid userId,
        string clientId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken
    )
    {
        var sessionIds = await (
            from grant in dbContext.OAuthGrants.AsNoTracking()
            join session in dbContext.UserSessions.AsNoTracking() on grant.SessionId equals session.Id
            where
                session.UserId == userId
                && session.Type == SessionType.OAuth
                && grant.ClientId == clientId
                && session.RevokedAtUtc == null
                && session.ExpiresAtUtc > nowUtc
            orderby session.Id
            select session.Id
        ).ToListAsync(cancellationToken);

        var replaced = 0;
        foreach (var sessionId in sessionIds)
        {
            await sessions.AcquireSessionLockAsync(sessionId, cancellationToken);
            if (
                await sessions.RevokeSessionAsync(
                    sessionId,
                    nowUtc,
                    SessionRevocationReason.Replaced,
                    RefreshTokenRevocationReason.Replaced,
                    cancellationToken
                )
            )
            {
                replaced++;
            }
        }

        return replaced;
    }

    public async Task<IReadOnlyList<ActiveOAuthGrant>> ListActiveByUserAsync(
        Guid userId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken
    ) =>
        await (
            from grant in dbContext.OAuthGrants.AsNoTracking()
            join session in dbContext.UserSessions.AsNoTracking() on grant.SessionId equals session.Id
            where
                session.UserId == userId
                && session.Type == SessionType.OAuth
                && session.RevokedAtUtc == null
                && session.ExpiresAtUtc > nowUtc
            orderby session.CreatedAtUtc descending
            select new ActiveOAuthGrant(
                session.Id,
                grant.ClientId,
                grant.ClientName,
                grant.Scope,
                grant.Resource,
                session.CreatedAtUtc,
                session.ExpiresAtUtc
            )
        ).ToListAsync(cancellationToken);

    private static long ComputeLockKey(string value)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(value), hash);
        return BitConverter.ToInt64(hash);
    }
}
