using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.GetPage;

public sealed class GetPageQueryHandler(IPageAccessResolver accessResolver) : IQueryHandler<GetPageQuery, Result<PageResponse>>
{
    public async Task<Result<PageResponse>> Handle(GetPageQuery query, CancellationToken cancellationToken)
    {
        var page = await accessResolver.RequireReadPageAsync(query.PageId, query.Code, cancellationToken);

        return page.IsSuccess ? Result.Success(PageResponse.From(page.Value!)) : page.Error;
    }
}
