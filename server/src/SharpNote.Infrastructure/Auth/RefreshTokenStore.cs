using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Auth;

internal sealed class RefreshTokenStore(SharpNoteDbContext dbContext) : IRefreshTokenStore, IExpiredRefreshTokenCleaner
{
    public void Add(RefreshToken token) => dbContext.RefreshTokens.Add(token);

    public Task<StoredRefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext
            .RefreshTokens.Where(candidate => candidate.TokenHash == tokenHash)
            .Select(candidate => new StoredRefreshToken(
                candidate.UserId,
                candidate.FamilyId,
                candidate.RevokedAtUtc,
                candidate.RevokedReason,
                candidate.ExpiresAtUtc
            ))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<Guid?> FindActiveFamilyIdAsync(string tokenHash, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        dbContext
            .RefreshTokens.Where(candidate => candidate.TokenHash == tokenHash && candidate.ExpiresAtUtc > nowUtc)
            .Select(candidate => (Guid?)candidate.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> TryMarkRotatedAsync(string tokenHash, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var consumed = await dbContext
            .RefreshTokens.Where(candidate =>
                candidate.TokenHash == tokenHash && candidate.RevokedAtUtc == null && candidate.ExpiresAtUtc > nowUtc
            )
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(candidate => candidate.RevokedAtUtc, nowUtc)
                        .SetProperty(candidate => candidate.RevokedReason, RefreshTokenRevocationReason.Rotated),
                cancellationToken
            );

        return consumed == 1;
    }

    public Task<int> RevokeFamilyAsync(
        Guid familyId,
        DateTimeOffset nowUtc,
        RefreshTokenRevocationReason reason,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .RefreshTokens.Where(candidate =>
                candidate.FamilyId == familyId && candidate.RevokedAtUtc == null && candidate.ExpiresAtUtc > nowUtc
            )
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(candidate => candidate.RevokedAtUtc, nowUtc)
                        .SetProperty(candidate => candidate.RevokedReason, reason),
                cancellationToken
            );

    public Task<int> DeleteExpiredAsync(DateTimeOffset nowUtc, int batchSize, CancellationToken cancellationToken) =>
        dbContext
            .RefreshTokens.Where(candidate => candidate.ExpiresAtUtc <= nowUtc)
            .OrderBy(candidate => candidate.ExpiresAtUtc)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);
}
