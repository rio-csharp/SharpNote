using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.PersonalAccessTokens.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class PersonalAccessTokenRepository(SharpNoteDbContext dbContext) : IPersonalAccessTokenRepository
{
    public void Add(PersonalAccessToken token) => dbContext.PersonalAccessTokens.Add(token);

    public Task AcquireUserLockAsync(Guid userId, CancellationToken cancellationToken)
    {
        var lockKey = ComputeLockKey($"pat:{userId:N}");
        return dbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);
    }

    public async Task<IReadOnlyList<PersonalAccessToken>> ListActiveByUserAsync(
        Guid userId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .PersonalAccessTokens.AsNoTracking()
            .Where(token => token.UserId == userId && (token.ExpiresAtUtc == null || token.ExpiresAtUtc > nowUtc))
            .OrderByDescending(token => token.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<int> CountActiveByUserAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        dbContext.PersonalAccessTokens.CountAsync(
            token => token.UserId == userId && (token.ExpiresAtUtc == null || token.ExpiresAtUtc > nowUtc),
            cancellationToken
        );

    public async Task<bool> DeleteByIdForUserAsync(Guid tokenId, Guid userId, CancellationToken cancellationToken)
    {
        var deleted = await dbContext
            .PersonalAccessTokens.Where(token => token.Id == tokenId && token.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        return deleted == 1;
    }

    private static long ComputeLockKey(string value)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(value), hash);
        return BitConverter.ToInt64(hash);
    }
}
