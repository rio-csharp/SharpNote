using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.ChangePageSlug;

public sealed record ChangePageSlugCommand(Guid PageId, string Slug) : ICommand<Result<PageResponse>>;
