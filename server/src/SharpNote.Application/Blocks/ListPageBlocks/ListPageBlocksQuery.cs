using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Blocks.ListPageBlocks;

public sealed record ListPageBlocksQuery(Guid PageId, string? Code = null) : IQuery<Result<IReadOnlyList<BlockResponse>>>;
