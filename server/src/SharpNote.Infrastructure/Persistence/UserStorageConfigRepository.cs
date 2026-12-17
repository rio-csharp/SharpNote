using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class UserStorageConfigRepository(SharpNoteDbContext dbContext) : IUserStorageConfigRepository
{
    public Task<UserStorageConfig?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.UserStorageConfigs.SingleOrDefaultAsync(config => config.UserId == userId, cancellationToken);

    public void Add(UserStorageConfig config) => dbContext.UserStorageConfigs.Add(config);

    public void Remove(UserStorageConfig config) => dbContext.UserStorageConfigs.Remove(config);
}
