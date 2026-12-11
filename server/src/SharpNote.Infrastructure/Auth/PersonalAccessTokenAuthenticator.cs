using Microsoft.EntityFrameworkCore;
using SharpNote.Application.PersonalAccessTokens.Abstractions;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Auth;

internal sealed class PersonalAccessTokenAuthenticator(
    SharpNoteDbContext dbContext,
    IPersonalAccessTokenHasher hasher,
    TimeProvider timeProvider
) : IPersonalAccessTokenAuthenticator
{
    private static readonly TimeSpan LastUsedUpdateInterval = TimeSpan.FromMinutes(5);

    public async Task<AuthenticatedPersonalAccessToken?> AuthenticateAsync(string plaintextToken, CancellationToken cancellationToken)
    {
        var tokenHash = hasher.TryComputeHash(plaintextToken);
        if (tokenHash is null)
        {
            return null;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var match = await dbContext
            .PersonalAccessTokens.AsNoTracking()
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => new
            {
                token.Id,
                token.UserId,
                token.Scope,
                token.ExpiresAtUtc,
                token.RevokedAtUtc,
                token.LastUsedAtUtc,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (match is null || match.RevokedAtUtc is not null || (match.ExpiresAtUtc is not null && nowUtc >= match.ExpiresAtUtc.Value))
        {
            return null;
        }

        if (match.LastUsedAtUtc is null || nowUtc - match.LastUsedAtUtc.Value >= LastUsedUpdateInterval)
        {
            var staleThreshold = nowUtc - LastUsedUpdateInterval;
            await dbContext
                .PersonalAccessTokens.Where(token =>
                    token.Id == match.Id && (token.LastUsedAtUtc == null || token.LastUsedAtUtc <= staleThreshold)
                )
                .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.LastUsedAtUtc, nowUtc), cancellationToken);
        }

        return new AuthenticatedPersonalAccessToken(match.Id, match.UserId, match.Scope);
    }
}
