using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Blocks.Markdown;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Blocks.ExportPageMarkdown;

public sealed class ExportPageMarkdownQueryHandler(IPageAccessResolver accessResolver, IBlockRepository blockRepository)
    : IQueryHandler<ExportPageMarkdownQuery, Result<ExportPageMarkdownResponse>>
{
    public async Task<Result<ExportPageMarkdownResponse>> Handle(ExportPageMarkdownQuery query, CancellationToken cancellationToken)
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
        var markdown = MarkdownBlockExporter.Export(blocks);

        return Result.Success(new ExportPageMarkdownResponse(page.Slug, markdown));
    }
}
