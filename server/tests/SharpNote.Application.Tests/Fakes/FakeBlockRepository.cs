using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeBlockRepository : IBlockRepository
{
    private readonly List<Block> _pendingAdd = [];
    private readonly List<Block> _pendingRemove = [];

    public List<Block> Blocks { get; } = [];

    public void Commit()
    {
        Blocks.AddRange(_pendingAdd);
        _pendingAdd.Clear();

        foreach (var block in _pendingRemove)
        {
            Blocks.Remove(block);
        }

        _pendingRemove.Clear();
    }

    public Task<IReadOnlyList<Block>> ListByPageAsync(Guid pageId, CancellationToken cancellationToken, bool asNoTracking = false) =>
        Task.FromResult<IReadOnlyList<Block>>(
            Blocks
                .Where(block => block.PageId == pageId)
                .OrderBy(block => block.SortKey, StringComparer.Ordinal)
                .ThenBy(block => block.Id)
                .ToList()
        );

    public Task<IReadOnlyList<BlockUpdateTarget>> ListUpdateTargetsAsync(Guid pageId, Guid[] blockIds, CancellationToken cancellationToken)
    {
        var page = Blocks.Where(block => block.PageId == pageId).ToList();
        return Task.FromResult<IReadOnlyList<BlockUpdateTarget>>(
            page.Where(block => blockIds.Contains(block.Id))
                .Select(block => new BlockUpdateTarget(block, page.Any(child => child.ParentBlockId == block.Id), page.Count))
                .ToList()
        );
    }

    public void Add(Block block) => _pendingAdd.Add(block);

    public void AddRange(IEnumerable<Block> blocks) => _pendingAdd.AddRange(blocks);

    public void RemoveRange(IEnumerable<Block> blocks) => _pendingRemove.AddRange(blocks);
}
