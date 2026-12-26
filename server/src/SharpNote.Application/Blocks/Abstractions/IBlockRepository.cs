using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Abstractions;

public sealed record BlockUpdateTarget(Block Block, bool HasChildren, int PageBlockCount);

public interface IBlockRepository
{
    Task<IReadOnlyList<Block>> ListByPageAsync(Guid pageId, CancellationToken cancellationToken, bool asNoTracking = false);

    Task<IReadOnlyList<BlockUpdateTarget>> ListUpdateTargetsAsync(Guid pageId, Guid[] blockIds, CancellationToken cancellationToken);

    void Add(Block block);

    void AddRange(IEnumerable<Block> blocks);

    void RemoveRange(IEnumerable<Block> blocks);
}
