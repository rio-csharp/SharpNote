using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.GetPageByUrl;

public sealed record GetPageByUrlQuery(string UserName, string NotebookSlug, string PageSlug, string? Code = null)
    : IQuery<Result<PageResponse>>;
