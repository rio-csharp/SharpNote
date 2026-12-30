using Microsoft.EntityFrameworkCore;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.Sessions.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class OAuthGrantStore(SharpNoteDbContext dbContext, ISessionStore sessions) : IOAuthGrantStore
{
    public void Add(OAuthGrant grant) => dbContext.OAuthGrants.Add(grant);

    public Task<OAuthGrant?> FindBySessionIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        dbContext.OAuthGrants.AsNoTracking().SingleOrDefaultAsync(g => g.SessionId == sessionId, cancellationToken);

    public Task AcquireUserClientLockAsync(Guid userId, string clientId, CancellationToken cancellationToken) =>
        dbContext.AcquireAdvisoryXactLockAsync($"oauth_grant:{userId:N}:{clientId}", cancellationToken);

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
}
