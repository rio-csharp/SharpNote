using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.UpdatePage;

public sealed record UpdatePageCommand(Guid PageId, string Title, bool? IsArchived) : ICommand<Result<PageResponse>>;
