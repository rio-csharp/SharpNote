using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Blocks.Native;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Blocks.ExportPageNative;

public sealed class ExportPageNativeQueryHandler(IPageAccessResolver accessResolver, IBlockRepository blockRepository)
    : IQueryHandler<ExportPageNativeQuery, Result<string>>
{
    public async Task<Result<string>> Handle(ExportPageNativeQuery query, CancellationToken cancellationToken)
    {
        var pageResult = await accessResolver.RequireReadPageAsync(query.PageId, query.Code, cancellationToken);
        if (!pageResult.IsSuccess)
        {
            return pageResult.Error;
        }

        var page = pageResult.Value!;
        if (!page.CanHaveContent)
        {
            return BlockErrors.PageCannotHaveContent;
        }

        var blocks = await blockRepository.ListByPageAsync(page.Id, cancellationToken, asNoTracking: true);
        var responses = blocks.Select(BlockResponse.From).ToList();

        return Result.Success(NativeDocument.Export(responses));
    }
}
