using Microsoft.EntityFrameworkCore;
using SharpNote.Application.OAuth.Abstractions;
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

internal sealed class OAuthRefreshTokenStore(SharpNoteDbContext dbContext) : IOAuthRefreshTokenStore
{
    public void Add(OAuthRefreshToken token) => dbContext.OAuthRefreshTokens.Add(token);

    public Task<OAuthRefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.OAuthRefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public Task AcquireFamilyLockAsync(Guid familyId, CancellationToken cancellationToken)
    {
        var bytes = familyId.ToByteArray();
        var lockKey = BitConverter.ToInt64(bytes, 0) ^ BitConverter.ToInt64(bytes, 8);
        return dbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);
    }

    public async Task<bool> TryRevokeActiveAsync(Guid tokenId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var affected = await dbContext
            .OAuthRefreshTokens.Where(t => t.Id == tokenId && t.RevokedAtUtc == null && t.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, nowUtc), cancellationToken);

        return affected == 1;
    }

    public Task RevokeFamilyAsync(Guid familyId, DateTimeOffset revokedAtUtc, CancellationToken cancellationToken) =>
        dbContext
            .OAuthRefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, revokedAtUtc), cancellationToken);

    public Task<int> RevokeFamilyForUserAsync(
        Guid familyId,
        Guid userId,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .OAuthRefreshTokens.Where(t => t.FamilyId == familyId && t.UserId == userId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, revokedAtUtc), cancellationToken);

    public Task<int> DeleteFamilyForUserAsync(Guid familyId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.OAuthRefreshTokens.Where(t => t.FamilyId == familyId && t.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<OAuthGrantFamily>> ListFamiliesByUserAsync(
        Guid userId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .OAuthRefreshTokens.AsNoTracking()
            .Where(t => t.UserId == userId)
            .GroupBy(t => t.FamilyId)
            .Where(g => g.All(t => t.RevokedAtUtc != null) || g.Any(t => t.RevokedAtUtc == null && t.ExpiresAtUtc > nowUtc))
            .OrderByDescending(g => g.Min(t => t.CreatedAtUtc))
            .Select(g => new OAuthGrantFamily(
                g.Key,
                g.OrderByDescending(t => t.CreatedAtUtc).First().ClientId,
                g.OrderByDescending(t => t.CreatedAtUtc).First().ClientName,
                g.OrderByDescending(t => t.CreatedAtUtc).First().Scope,
                g.Min(t => t.CreatedAtUtc),
                g.OrderByDescending(t => t.CreatedAtUtc).First().ExpiresAtUtc,
                g.All(t => t.RevokedAtUtc != null)
            ))
            .ToListAsync(cancellationToken);
}
