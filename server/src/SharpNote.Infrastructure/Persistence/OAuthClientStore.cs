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
