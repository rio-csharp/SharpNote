using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Abstractions;

public interface IBlockReadStore
{
    Task<IReadOnlyList<Block>> ListByPageAsync(Guid pageId, CancellationToken cancellationToken);
}
