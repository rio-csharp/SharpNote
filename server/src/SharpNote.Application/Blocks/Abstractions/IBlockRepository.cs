using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Abstractions;

public interface IBlockRepository
{
    Task<IReadOnlyList<Block>> ListByPageAsync(Guid pageId, CancellationToken cancellationToken, bool asNoTracking = false);

    void Add(Block block);

    void AddRange(IEnumerable<Block> blocks);

    void RemoveRange(IEnumerable<Block> blocks);
}
