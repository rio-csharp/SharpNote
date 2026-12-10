using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Common.Abstractions;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class DatabaseReadinessProbe(SharpNoteDbContext dbContext) : IDatabaseReadinessProbe
{
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken) =>
        !(await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).Any();
}
