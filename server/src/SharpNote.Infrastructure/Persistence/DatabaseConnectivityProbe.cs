using SharpNote.Application.Common.Abstractions;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class DatabaseConnectivityProbe(SharpNoteDbContext dbContext) : IDatabaseConnectivityProbe
{
    public Task<bool> CanConnectAsync(CancellationToken cancellationToken) => dbContext.Database.CanConnectAsync(cancellationToken);
}
