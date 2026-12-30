using Microsoft.EntityFrameworkCore;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence;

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
