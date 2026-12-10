using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Blocks.ListPageBlocks;

public sealed class ListPageBlocksQueryHandler(IPageAccessResolver accessResolver, IBlockReadStore blockReadStore)
    : IQueryHandler<ListPageBlocksQuery, Result<IReadOnlyList<BlockResponse>>>
{
    public async Task<Result<IReadOnlyList<BlockResponse>>> Handle(ListPageBlocksQuery query, CancellationToken cancellationToken)
    {
        var pageResult = await accessResolver.RequireReadPageAsync(query.PageId, query.Code, cancellationToken);
        if (!pageResult.IsSuccess)
        {
            return pageResult.Error;
        }

        if (!pageResult.Value!.CanHaveContent)
        {
            return BlockErrors.PageCannotHaveContent;
        }

        var blocks = await blockReadStore.ListByPageAsync(pageResult.Value.Id, cancellationToken);
        return Result.Success<IReadOnlyList<BlockResponse>>(blocks.Select(BlockResponse.From).ToList());
    }
}
