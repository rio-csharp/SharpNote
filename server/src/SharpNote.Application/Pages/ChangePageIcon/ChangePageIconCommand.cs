using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.ChangePageIcon;

public sealed record ChangePageIconCommand(Guid PageId, string? Icon) : ICommand<Result<PageResponse>>;
