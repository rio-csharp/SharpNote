using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Domain.Blocks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class BlockReadStore(SharpNoteDbContext dbContext) : IBlockReadStore
{
    public async Task<IReadOnlyList<Block>> ListByPageAsync(Guid pageId, CancellationToken cancellationToken) =>
        await dbContext
            .Blocks.AsNoTracking()
            .Where(block => block.PageId == pageId)
            .OrderBy(block => block.SortKey)
            .ThenBy(block => block.Id)
            .ToListAsync(cancellationToken);
}
