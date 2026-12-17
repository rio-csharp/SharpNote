using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Vault;
using SharpNote.Domain.Security;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class UserVaultRepository(SharpNoteDbContext dbContext) : IUserVaultRepository
{
    public Task<UserVault?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.UserVaults.SingleOrDefaultAsync(vault => vault.UserId == userId, cancellationToken);

    public void Add(UserVault vault) => dbContext.UserVaults.Add(vault);

    public void Remove(UserVault vault) => dbContext.UserVaults.Remove(vault);
}
