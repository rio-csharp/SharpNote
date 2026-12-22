using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.ChangePageTitle;

public sealed record ChangePageTitleCommand(Guid PageId, string Title) : ICommand<Result<PageResponse>>;
