using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Domain.Blocks;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class BlockRepository(SharpNoteDbContext dbContext) : IBlockRepository
{
    public async Task<IReadOnlyList<Block>> ListByPageAsync(Guid pageId, CancellationToken cancellationToken, bool asNoTracking = false)
    {
        IQueryable<Block> query = dbContext.Blocks;
        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        return await query
            .Where(block => block.PageId == pageId)
            .OrderBy(block => block.SortKey)
            .ThenBy(block => block.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BlockUpdateTarget>> ListUpdateTargetsAsync(
        Guid pageId,
        Guid[] blockIds,
        CancellationToken cancellationToken
    )
    {
        var page = dbContext.Blocks.Where(block => block.PageId == pageId);
        return await page.Where(block => blockIds.Contains(block.Id))
            .Select(block => new BlockUpdateTarget(block, page.Any(child => child.ParentBlockId == block.Id), page.Count()))
            .ToListAsync(cancellationToken);
    }

    public void Add(Block block) => dbContext.Blocks.Add(block);

    public void AddRange(IEnumerable<Block> blocks) => dbContext.Blocks.AddRange(blocks);

    public void RemoveRange(IEnumerable<Block> blocks) => dbContext.Blocks.RemoveRange(blocks);
}
