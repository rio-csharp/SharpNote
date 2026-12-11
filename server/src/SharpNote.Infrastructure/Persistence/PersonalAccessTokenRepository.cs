using Microsoft.EntityFrameworkCore;
using SharpNote.Application.PersonalAccessTokens.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class PersonalAccessTokenRepository(SharpNoteDbContext dbContext) : IPersonalAccessTokenRepository
{
    public void Add(PersonalAccessToken token) => dbContext.PersonalAccessTokens.Add(token);

    public Task<PersonalAccessToken?> FindByIdForUserAsync(Guid tokenId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.PersonalAccessTokens.SingleOrDefaultAsync(token => token.Id == tokenId && token.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<PersonalAccessToken>> ListByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await dbContext
            .PersonalAccessTokens.AsNoTracking()
            .Where(token => token.UserId == userId)
            .OrderByDescending(token => token.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<int> CountActiveByUserAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        dbContext.PersonalAccessTokens.CountAsync(
            token => token.UserId == userId && token.RevokedAtUtc == null && (token.ExpiresAtUtc == null || token.ExpiresAtUtc > nowUtc),
            cancellationToken
        );
}
