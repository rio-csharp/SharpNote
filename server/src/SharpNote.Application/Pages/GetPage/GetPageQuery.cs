using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.GetPage;

public sealed record GetPageQuery(Guid PageId, string? Code = null) : IQuery<Result<PageResponse>>;
