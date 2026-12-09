using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.MovePage;

public sealed record MovePageCommand(Guid PageId, Guid? ParentId, Guid? AfterPageId) : ICommand<Result<PageResponse>>;
