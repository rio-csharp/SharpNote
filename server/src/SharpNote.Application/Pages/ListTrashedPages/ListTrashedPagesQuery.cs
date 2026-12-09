using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.ListTrashedPages;

public sealed record ListTrashedPagesQuery(Guid NotebookId, int Page = 1, int PageSize = PagePaging.DefaultPageSize)
    : IQuery<Result<PagedResponse<TrashedPageResponse>>>;
